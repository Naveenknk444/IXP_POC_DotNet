using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

// Converts raw UiPath IXP extraction JSON into a small JSON holding
// just field name, value and confidence for each of the 50 fields.

const string InputDir = @"C:\IXP_POC\output";            // raw IXP JSON
const string OutputDir = @"C:\IXP_POC\formatted";        // formatted JSON, same file name
const string ArchiveDir = @"C:\IXP_POC\archive";         // raw JSON after formatting
const string FailedDir = @"C:\IXP_POC\formatted_failed"; // raw JSON that could not be formatted

const string TableField = "Promissory Note";
const string BodyFieldId = "Promissory Note.Body";
const string Missing = "NULL";

var writeOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // keep & and non-ASCII readable
};

foreach (var dir in new[] { InputDir, OutputDir, ArchiveDir, FailedDir })
    Directory.CreateDirectory(dir);

Console.WriteLine($"Watching {InputDir} ... press Ctrl+C to stop.");

while (true)
{
    foreach (var file in Directory.GetFiles(InputDir, "*.json").Where(IsReady))
        ProcessFile(file);

    await Task.Delay(5000);
}

// false while a file is still being written
bool IsReady(string path)
{
    try { using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
    catch (IOException) { return false; }
}

void ProcessFile(string file)
{
    var name = Path.GetFileName(file);
    void Log(string msg) => Console.WriteLine($"[{name}] {msg}");

    Log("Processing");
    try
    {
        var fields = ReadBodyFields(File.ReadAllText(file));
        var missing = fields.Count(f => f!["value"]!.GetValueKind() == JsonValueKind.String
                                        && f["value"]!.GetValue<string>() == Missing);
        Log($"Read {fields.Count} fields ({missing} missing)");

        var output = new JsonObject
        {
            ["sourceFile"] = name,
            ["processedAt"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            ["fields"] = fields
        };

        var outFile = Path.Combine(OutputDir, name);
        File.WriteAllText(outFile, output.ToJsonString(writeOptions));
        Log($"Saved: {outFile}");

        File.Move(file, Path.Combine(ArchiveDir, name), true);
        Log("Moved raw file to archive");
    }
    catch (Exception e)
    {
        Log($"FAILED: {e.Message}");
        try
        {
            File.Move(file, Path.Combine(FailedDir, name), true);
            Log("Moved raw file to formatted_failed");
        }
        catch (Exception moveError)
        {
            Log($"Could not move raw file to formatted_failed: {moveError.Message}");
        }
    }
}

// Returns one { field, value, confidence } entry per Body field, in the raw JSON's order.
JsonArray ReadBodyFields(string rawJson)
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

        result.Add(entry);
    }

    return result;
}

// First array element whose string property equals the wanted text, or null.
JsonElement? Find(JsonElement array, string property, string wanted)
{
    foreach (var item in array.EnumerateArray())
        if (item.TryGetProperty(property, out var p) && p.GetString() == wanted)
            return item;
    return null;
}

JsonElement FirstValue(JsonElement? field, string what)
{
    var values = field!.Value.GetProperty("Values");
    if (values.GetArrayLength() == 0) throw new Exception($"\"{what}\" has no values");
    return values[0];
}
