using System.Text.Json;
using System.Text.Json.Nodes;

namespace IXP_JsonFormatter;

// Reads the Body fields out of a raw UiPath IXP extraction JSON.
public static class ExtractionResultReader
{
    public const string Missing = "NULL";

    const string TableField = "Promissory Note";
    const string BodyFieldId = "Promissory Note.Body";

    // Returns one { field, value, confidence } entry per Body field, in the raw JSON's order.
    public static JsonArray ReadBodyFields(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);

        var topFields = doc.RootElement;
        foreach (var key in new[] { "result", "extractionResult", "ResultsDocument", "Fields" })
            topFields = topFields.TryGetProperty(key, out var next)
                ? next
                : throw new Exception($"\"{key}\" not found in the raw JSON");

        var table = Find(topFields, "FieldName", TableField)
            ?? throw new Exception($"Field \"{TableField}\" not found");

        // The table has two components: Header (field names only, ignored) and Body (the values).
        var body = Find(FirstValue(table, TableField).GetProperty("Components"), "FieldId", BodyFieldId)
            ?? throw new Exception($"Component \"{BodyFieldId}\" not found");

        var result = new JsonArray();
        foreach (var field in FirstValue(body, BodyFieldId).GetProperty("Components").EnumerateArray())
            result.Add(ReadField(field));

        return result;
    }

    static JsonObject ReadField(JsonElement field)
    {
        var entry = new JsonObject
        {
            ["field"] = field.GetProperty("FieldName").GetString(),
            ["value"] = Missing,
            ["confidence"] = Missing
        };

        var isMissing = field.TryGetProperty("IsMissing", out var m) && m.ValueKind == JsonValueKind.True;
        var hasValue = field.TryGetProperty("Values", out var values)
                       && values.ValueKind == JsonValueKind.Array && values.GetArrayLength() > 0;

        if (!isMissing && hasValue)
        {
            var first = values[0];
            if (first.TryGetProperty("Value", out var v) && v.ValueKind == JsonValueKind.String)
                entry["value"] = v.GetString();
            if (first.TryGetProperty("Confidence", out var c) && c.ValueKind == JsonValueKind.Number)
                entry["confidence"] = Math.Round(c.GetDouble(), 4);
        }

        return entry;
    }

    // First array element whose string property equals the wanted text, or null.
    static JsonElement? Find(JsonElement array, string property, string wanted)
    {
        foreach (var item in array.EnumerateArray())
            if (item.TryGetProperty(property, out var p) && p.GetString() == wanted)
                return item;
        return null;
    }

    static JsonElement FirstValue(JsonElement? field, string what)
    {
        var values = field!.Value.GetProperty("Values");
        if (values.GetArrayLength() == 0) throw new Exception($"\"{what}\" has no values");
        return values[0];
    }
}
