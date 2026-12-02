using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ServiceBusEmulatorExplorer.IntegrationTests.Fixtures;

/// <summary>
/// Checks a JSON value against a tool's output schema the way a validating MCP client does, for the keywords the SDK
/// generates: <c>type</c>, <c>properties</c>, <c>required</c>, <c>additionalProperties</c>, <c>items</c>,
/// <c>$ref</c>, <c>anyOf</c>, <c>pattern</c>, <c>format: date-time</c> and boolean schemas.
/// </summary>
public static class OutputSchema
{
    /// <summary>
    /// Every place where <paramref name="value"/> breaks <paramref name="schema"/>, as a JSON path and a reason.
    /// </summary>
    public static IReadOnlyList<string> Violations(JsonElement schema, JsonElement value)
    {
        List<string> violations = [];
        Check(schema, schema, value, "$", violations);
        return violations;
    }

    private static void Check(JsonElement root, JsonElement schema, JsonElement value, string path,
        List<string> violations)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            violations.Add($"{path}: the schema allows no value");
            return;
        }

        if (schema.TryGetProperty("$ref", out JsonElement reference))
        {
            Check(root, Resolve(root, reference.GetString()!), value, path, violations);
        }

        if (schema.TryGetProperty("anyOf", out JsonElement anyOf)
            && !anyOf.EnumerateArray().Any(option => Violations(root, option, value).Count == 0))
        {
            violations.Add($"{path}: matches none of anyOf");
        }

        if (schema.TryGetProperty("type", out JsonElement type) && !TypeAllows(type, value))
        {
            violations.Add($"{path}: {value.ValueKind} is not allowed by type {type.GetRawText()}");
            return;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                CheckObject(root, schema, value, path, violations);
                break;
            case JsonValueKind.Array when schema.TryGetProperty("items", out JsonElement items):
                int index = 0;
                foreach (JsonElement item in value.EnumerateArray())
                {
                    Check(root, items, item, $"{path}[{index++}]", violations);
                }

                break;
            case JsonValueKind.String:
                CheckString(schema, value.GetString()!, path, violations);
                break;
        }
    }

    private static List<string> Violations(JsonElement root, JsonElement schema, JsonElement value)
    {
        List<string> violations = [];
        Check(root, schema, value, "$", violations);
        return violations;
    }

    private static void CheckObject(JsonElement root, JsonElement schema, JsonElement value, string path,
        List<string> violations)
    {
        bool hasProperties = schema.TryGetProperty("properties", out JsonElement properties);
        if (schema.TryGetProperty("required", out JsonElement required))
        {
            foreach (JsonElement name in required.EnumerateArray())
            {
                if (!value.TryGetProperty(name.GetString()!, out _))
                {
                    violations.Add($"{path}.{name.GetString()}: required property is missing");
                }
            }
        }

        foreach (JsonProperty property in value.EnumerateObject())
        {
            string propertyPath = $"{path}.{property.Name}";
            if (hasProperties && properties.TryGetProperty(property.Name, out JsonElement propertySchema))
            {
                Check(root, propertySchema, property.Value, propertyPath, violations);
            }
            else if (schema.TryGetProperty("additionalProperties", out JsonElement additional))
            {
                Check(root, additional, property.Value, propertyPath, violations);
            }
        }
    }

    private static void CheckString(JsonElement schema, string value, string path, List<string> violations)
    {
        if (schema.TryGetProperty("pattern", out JsonElement pattern) && !Regex.IsMatch(value, pattern.GetString()!))
        {
            violations.Add($"{path}: does not match pattern {pattern.GetString()}");
        }

        if (schema.TryGetProperty("format", out JsonElement format) && format.GetString() == "date-time"
                                                                    && !DateTimeOffset.TryParse(value,
                                                                        CultureInfo.InvariantCulture,
                                                                        DateTimeStyles.None, out _))
        {
            violations.Add($"{path}: is not a date-time");
        }
    }

    private static bool TypeAllows(JsonElement type, JsonElement value)
    {
        return type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Any(name => TypeAllows(name.GetString()!, value))
            : TypeAllows(type.GetString()!, value);
    }

    private static bool TypeAllows(string type, JsonElement value)
    {
        return type switch
        {
            "null" => value.ValueKind == JsonValueKind.Null,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.GetDecimal() % 1 == 0,
            _ => throw new NotSupportedException($"JSON schema type {type}")
        };
    }

    private static JsonElement Resolve(JsonElement root, string reference)
    {
        if (!reference.StartsWith('#'))
        {
            throw new NotSupportedException($"$ref {reference}");
        }

        JsonElement target = root;
        foreach (string segment in reference.TrimStart('#').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string name = segment.Replace("~1", "/").Replace("~0", "~");
            target = target.ValueKind == JsonValueKind.Array
                ? target[int.Parse(name, CultureInfo.InvariantCulture)]
                : target.GetProperty(name);
        }

        return target;
    }
}
