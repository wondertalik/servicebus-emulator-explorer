using System.Text.Json;
using ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Mcp;

/// <summary>
/// The schema check itself, so that a passing tool test means the payload really satisfies its schema.
/// </summary>
public sealed class OutputSchemaTests
{
    private const string Schema = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "name": { "type": "string" },
                                      "note": { "type": ["string", "null"] },
                                      "count": { "type": "integer" },
                                      "when": { "type": ["string", "null"], "format": "date-time" },
                                      "span": { "type": "string", "pattern": "^\\d{2}:\\d{2}:\\d{2}$" },
                                      "items": {
                                        "type": "array",
                                        "items": {
                                          "type": "object",
                                          "properties": { "id": { "type": ["string", "null"] }, "inner": { "type": "object" } },
                                          "required": ["id"]
                                        }
                                      },
                                      "again": { "$ref": "#/properties/items/items" },
                                      "map": { "type": "object", "additionalProperties": { "type": "string" } },
                                      "any": true
                                    },
                                    "required": ["name", "note"]
                                  }
                                  """;

    [Fact]
    public void A_payload_with_explicit_nulls_satisfies_the_schema()
    {
        Check("""
              {"name":"a","note":null,"count":2,"when":null,"span":"00:01:00","items":[{"id":null}],
               "again":{"id":"x"},"map":{"k":"v"},"any":{"x":[1]}}
              """).ShouldBeEmpty();
    }

    [Fact]
    public void A_missing_required_property_is_reported_with_its_path()
    {
        Check("""{"name":"a"}""").ShouldBe(["$.note: required property is missing"]);
    }

    [Fact]
    public void A_missing_required_property_of_a_nested_array_item_or_a_ref_is_reported()
    {
        Check("""{"name":"a","note":null,"items":[{"id":"1"},{}],"again":{}}""")
            .ShouldBe(["$.items[1].id: required property is missing", "$.again.id: required property is missing"]);
    }

    [Theory]
    [InlineData("""{"name":null,"note":null}""", "$.name: Null is not allowed by type \"string\"")]
    [InlineData("""{"name":"a","note":null,"count":1.5}""", "$.count: Number is not allowed by type \"integer\"")]
    [InlineData("""{"name":"a","note":null,"span":"1 minute"}""",
        "$.span: does not match pattern ^\\d{2}:\\d{2}:\\d{2}$")]
    [InlineData("""{"name":"a","note":null,"when":"soon"}""", "$.when: is not a date-time")]
    [InlineData("""{"name":"a","note":null,"map":{"k":1}}""", "$.map.k: Number is not allowed by type \"string\"")]
    public void A_value_of_the_wrong_type_or_shape_is_reported(string json, string violation)
    {
        Check(json).ShouldBe([violation]);
    }

    private static IReadOnlyList<string> Check(string json)
    {
        return OutputSchema.Violations(JsonDocument.Parse(Schema).RootElement, JsonDocument.Parse(json).RootElement);
    }
}
