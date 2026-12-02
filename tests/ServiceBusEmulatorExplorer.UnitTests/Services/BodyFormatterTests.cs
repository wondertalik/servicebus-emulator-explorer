using System.Text;
using Bogus;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class BodyFormatterTests
{
    private readonly Faker _faker = new() { Random = new Randomizer(1902) };

    [Fact]
    public void BodyFormatter_pretty_prints_valid_json()
    {
        FormattedBody body = BodyFormatter.Format(Utf8("""{"id":7,"name":"Zoë","tags":["a","b"]}"""), showAll: false);

        body.Kind.ShouldBe(BodyKind.Json);
        body.Text.ShouldBe("""
                           {
                             "id": 7,
                             "name": "Zoë",
                             "tags": [
                               "a",
                               "b"
                             ]
                           }
                           """.ReplaceLineEndings("\n"));
        body.Truncated.ShouldBeFalse();
    }

    [Fact]
    public void BodyFormatter_keeps_text_that_is_not_json_as_it_is()
    {
        string text = "{not json} <b>bold</b> & " + _faker.Lorem.Sentence();

        FormattedBody body = BodyFormatter.Format(Utf8(text), showAll: false);

        body.Kind.ShouldBe(BodyKind.Text);
        body.Text.ShouldBe(text);
    }

    [Fact]
    public void BodyFormatter_shows_a_hex_preview_when_the_body_is_not_valid_utf8()
    {
        byte[] bytes =
            [0x48, 0x69, 0xFF, 0xFE, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C];

        FormattedBody body = BodyFormatter.Format(bytes, showAll: false);

        body.Kind.ShouldBe(BodyKind.Binary);
        body.Text.ShouldBe(
            "00000000  48 69 FF FE 00 01 02 03 04 05 06 07 08 09 0A 0B\n" +
            "00000010  0C");
    }

    [Fact]
    public void BodyFormatter_marks_an_empty_body()
    {
        FormattedBody body = BodyFormatter.Format(ReadOnlyMemory<byte>.Empty, showAll: false);

        body.Kind.ShouldBe(BodyKind.Empty);
        body.Text.ShouldBeEmpty();
    }

    [Fact]
    public void BodyFormatter_truncates_display_at_64_KB_unless_show_all()
    {
        string text = new('x', 256 * 1024);

        FormattedBody truncated = BodyFormatter.Format(Utf8(text), showAll: false);
        FormattedBody full = BodyFormatter.Format(Utf8(text), showAll: true);

        truncated.Truncated.ShouldBeTrue();
        truncated.Text.Length.ShouldBe(BodyFormatter.DisplayLimit);
        full.Truncated.ShouldBeFalse();
        full.Text.Length.ShouldBe(text.Length);
    }

    [Fact]
    public void BodyFormatter_does_not_split_a_surrogate_pair_when_truncating()
    {
        string text = new string('x', BodyFormatter.DisplayLimit - 1) + "😀" + "tail";

        FormattedBody body = BodyFormatter.Format(Utf8(text), showAll: false);

        body.Truncated.ShouldBeTrue();
        body.Text.ShouldBe(new string('x', BodyFormatter.DisplayLimit - 1));
    }

    [Fact]
    public void BodyFormatter_truncates_a_large_hex_preview_too()
    {
        byte[] bytes = Enumerable.Range(0, 256 * 1024).Select(i => (byte) (i % 256 == 0 ? 0xFF : i % 256)).ToArray();

        FormattedBody body = BodyFormatter.Format(bytes, showAll: false);

        body.Kind.ShouldBe(BodyKind.Binary);
        body.Truncated.ShouldBeTrue();
        body.Text.Length.ShouldBeLessThanOrEqualTo(BodyFormatter.DisplayLimit);
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }
}
