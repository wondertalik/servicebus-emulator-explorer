using System.Text;
using System.Text.Json;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Mcp.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class MessageBodyTests
{
    [Theory]
    [InlineData("""{"a":1}""")]
    [InlineData("[1,2,3]")]
    [InlineData("\"just a string\"")]
    [InlineData("42")]
    [InlineData("false")]
    public void MessageBody_valid_json_comes_as_json(string body)
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), 1000);

        form.Json.ShouldNotBeNull().GetRawText().ShouldBe(body);
        (form.Text, form.Base64, form.Truncated).ShouldBe((null, null, false));
    }

    /// <summary>
    /// As bodyJson a JSON null would leave all three body fields null.
    /// </summary>
    [Theory]
    [InlineData("null")]
    [InlineData(" null ")]
    public void MessageBody_the_json_literal_null_comes_as_text(string body)
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), 1000);

        form.Text.ShouldBe(body);
        (form.Json, form.Base64, form.Truncated).ShouldBe((null, null, false));
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("{not json")]
    [InlineData("")]
    [InlineData("ünïcode ✓ 🚀")]
    public void MessageBody_utf8_that_is_not_json_comes_as_text(string body)
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), 1000);

        form.Text.ShouldBe(body);
        (form.Json, form.Base64).ShouldBe((null, null));
        form.Bytes.ShouldBe(Encoding.UTF8.GetByteCount(body));
    }

    [Fact]
    public void MessageBody_invalid_utf8_comes_as_base64()
    {
        byte[] body = [0x7B, 0xC3, 0x28, 0x7D];

        MessageBodyForm form = MessageBody.Describe(body, 1000);

        form.Base64.ShouldBe(Convert.ToBase64String(body));
        (form.Json, form.Text, form.Truncated).ShouldBe((null, null, false));
    }

    [Fact]
    public void MessageBody_body_exactly_at_the_limit_is_not_truncated()
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes("""{"a":"bc"}"""), 10);

        form.Truncated.ShouldBeFalse();
        form.Json.ShouldNotBeNull();
    }

    [Fact]
    public void MessageBody_truncated_json_comes_as_text()
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes("""{"a":"bcdef"}"""), 8);

        form.Truncated.ShouldBeTrue();
        form.Json.ShouldBeNull();
        form.Text.ShouldBe("""{"a":"bc""");
        form.Bytes.ShouldBe(13);
    }

    [Theory]
    [InlineData("aé", 2, "a")]
    [InlineData("aé", 3, "aé")]
    [InlineData("a€b", 2, "a")]
    [InlineData("a€b", 3, "a")]
    [InlineData("a€b", 4, "a€")]
    [InlineData("a🚀b", 4, "a")]
    [InlineData("a🚀b", 5, "a🚀")]
    [InlineData("éa", 1, "")]
    public void MessageBody_truncation_never_splits_a_utf8_sequence(string body, int limit, string expected)
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), limit);

        form.Truncated.ShouldBe(Encoding.UTF8.GetByteCount(body) > limit);
        form.Text.ShouldBe(expected);
    }

    [Fact]
    public void MessageBody_truncated_binary_is_cut_at_the_limit_in_base64()
    {
        byte[] body = [0xFF, 0x01, 0x02, 0x03, 0x04];

        MessageBodyForm form = MessageBody.Describe(body, 3);

        form.Base64.ShouldBe(Convert.ToBase64String(body[..3]));
        form.Truncated.ShouldBeTrue();
        form.Bytes.ShouldBe(5);
    }

    [Fact]
    public void MessageBody_json_form_serializes_as_nested_json_not_a_string()
    {
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes("""{"a":[1,{"b":true}]}"""), 1000);

        JsonSerializer.Serialize(form.Json).ShouldBe("""{"a":[1,{"b":true}]}""");
    }

    /// <summary>
    /// The serializer for tool results stops at depth 64, and the result nests the body a few levels down.
    /// </summary>
    [Theory]
    [InlineData(10)]
    [InlineData(58)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(200)]
    public void MessageBody_deeply_nested_json_still_serializes_inside_a_peek_result(int depth)
    {
        string body = string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1);
        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), 100_000);

        PeekedMessage message1 = new(1, "deep-1", "Active", DateTimeOffset.UnixEpoch, 0, null, null, null, null,
            TimeSpan.FromMinutes(1), new Dictionary<string, string>(), null, null, null, form.Json, form.Text,
            form.Base64, form.Bytes, form.Truncated);
        PeekResult result = new("queue q", "active", [message1], null);
        string json = JsonSerializer.Serialize(result, McpEndpoint.ToolSerializerOptions);

        using JsonDocument parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 512 });
        JsonElement message = parsed.RootElement.GetProperty("messages")[0];
        (message.GetProperty("bodyJson").ValueKind == JsonValueKind.Null).ShouldNotBe(
            message.GetProperty("bodyText").ValueKind == JsonValueKind.Null);
        string returned = message.GetProperty("bodyJson").ValueKind == JsonValueKind.Null
            ? message.GetProperty("bodyText").GetString()!
            : message.GetProperty("bodyJson").GetRawText();
        returned.ShouldBe(body);
    }

    [Theory]
    [InlineData(48, true)]
    [InlineData(49, false)]
    public void MessageBody_json_nested_deeper_than_the_limit_comes_as_text(int depth, bool asJson)
    {
        string body = string.Concat(Enumerable.Repeat("[", depth)) + new string(']', depth);

        MessageBodyForm form = MessageBody.Describe(Encoding.UTF8.GetBytes(body), 1000);

        (form.Json is not null).ShouldBe(asJson);
        (form.Text is null).ShouldBe(asJson);
        (form.Json?.GetRawText() ?? form.Text).ShouldBe(body);
    }
}
