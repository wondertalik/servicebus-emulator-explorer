using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class PropertyValueTests
{
    private const string Marker = "value-marker-3f9b";

    [Theory]
    [InlineData("")]
    [InlineData("high")]
    [InlineData(" spaced ")]
    public void String_is_sent_as_typed(string text)
    {
        PropertyValue.Parse("note", PropertyType.String, text).ShouldBe(text);
    }

    [Theory]
    [InlineData("42", 42L)]
    [InlineData("-7", -7L)]
    [InlineData(" 3 ", 3L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    public void Whole_number_is_sent_as_a_long(string text, long expected)
    {
        PropertyValue.Parse("count", PropertyType.Number, text).ShouldBeOfType<long>().ShouldBe(expected);
    }

    [Theory]
    [InlineData("-0.5", -0.5)]
    [InlineData("2.5", 2.5)]
    [InlineData("1e20", 1e20)]
    [InlineData("1.0", 1.0)]
    [InlineData("1e2", 100.0)]
    [InlineData("9223372036854775808", 9223372036854775808d)]
    public void Other_number_is_sent_as_a_double(string text, double expected)
    {
        PropertyValue.Parse("ratio", PropertyType.Number, text).ShouldBeOfType<double>().ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData(Marker)]
    public void Text_that_is_not_a_number_is_refused_naming_the_key_only(string text)
    {
        FormatException refusal = Should.Throw<FormatException>(() =>
            PropertyValue.Parse("count", PropertyType.Number, text));

        refusal.Message.ShouldBe("The property \"count\" is not a number, for example 42 or 2.5.");
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData(" false ", false)]
    public void Boolean_is_true_or_false_in_any_case(string text, bool expected)
    {
        PropertyValue.Parse("urgent", PropertyType.Boolean, text).ShouldBeOfType<bool>().ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData(Marker)]
    public void Text_that_is_not_true_or_false_is_refused_naming_the_key_only(string text)
    {
        FormatException refusal = Should.Throw<FormatException>(() =>
            PropertyValue.Parse("urgent", PropertyType.Boolean, text));

        refusal.Message.ShouldBe("The property \"urgent\" is not true or false.");
    }

    [Theory]
    [InlineData("2026-12-13T10:00:00Z")]
    [InlineData("2026-12-13T11:00:00+01:00")]
    [InlineData("2026-12-13T10:00Z")]
    public void Date_with_z_or_an_offset_is_sent_as_a_point_in_time(string text)
    {
        PropertyValue.Parse("due", PropertyType.Date, text).ShouldBeOfType<DateTimeOffset>()
            .ShouldBe(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-12-13T10:00:00")]
    [InlineData("2026-12-13")]
    [InlineData("13/12/2026 10:00")]
    [InlineData(Marker)]
    public void Date_without_z_or_an_offset_is_refused_naming_the_key_only(string text)
    {
        FormatException refusal = Should.Throw<FormatException>(() =>
            PropertyValue.Parse("due", PropertyType.Date, text));

        refusal.Message.ShouldBe(
            "The property \"due\" is not a date with Z or an offset, for example 2026-12-13T10:00:00Z.");
    }

    [Theory]
    [InlineData("\"high\"", "high")]
    [InlineData("\"2026-12-13T10:00:00Z\"", "2026-12-13T10:00:00Z")]
    [InlineData("42", 42L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-0.5", -0.5)]
    [InlineData("1e20", 1e20)]
    [InlineData("4.0", 4.0)]
    [InlineData("1.0", 1.0)]
    [InlineData("1e2", 100.0)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void Json_value_keeps_its_type(string json, object expected)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        object value = PropertyValue.FromJson("key", document.RootElement);

        value.GetType().ShouldBe(expected.GetType());
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"a\":1}")]
    [InlineData("[1]")]
    public void Json_null_object_or_array_is_refused_naming_the_key_only(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        FormatException refusal = Should.Throw<FormatException>(() =>
            PropertyValue.FromJson("key", document.RootElement));

        refusal.Message.ShouldBe("The property \"key\" must be a string, number or boolean.");
    }

    [Fact]
    public void Text_of_a_value_is_invariant()
    {
        PropertyValue.Text("high").ShouldBe("high");
        PropertyValue.Text(42L).ShouldBe("42");
        PropertyValue.Text(2.5d).ShouldBe("2.5");
        PropertyValue.Text(true).ShouldBe("true");
        PropertyValue.Text(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero))
            .ShouldBe("2026-12-13T10:00:00.0000000+00:00");
    }
}
