using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IXP_JsonFormatter;

// Formats one raw JSON file: writes the small JSON, then archives the raw file.
public sealed class JsonFileFormatter(FormatterFolders folders)
{
    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // keep & and non-ASCII readable
    };

    public void ProcessFile(string file)
    {
        var name = Path.GetFileName(file);
        void Log(string msg) => Console.WriteLine($"[{name}] {msg}");

        Log("Processing");
        try
        {
            var fields = ExtractionResultReader.ReadBodyFields(File.ReadAllText(file));
            var missing = fields.Count(f => f!["value"]!.GetValueKind() == JsonValueKind.String
                                            && f["value"]!.GetValue<string>() == ExtractionResultReader.Missing);
            Log($"Read {fields.Count} fields ({missing} missing)");

            var output = new JsonObject
            {
                ["sourceFile"] = name,
                ["processedAt"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                ["fields"] = fields
            };

            var outFile = Path.Combine(folders.Output, name);
            File.WriteAllText(outFile, output.ToJsonString(WriteOptions));
            Log($"Saved: {outFile}");

            File.Move(file, Path.Combine(folders.Archive, name), true);
            Log("Moved raw file to archive");
        }
        catch (Exception e)
        {
            Log($"FAILED: {e.Message}");
            try
            {
                File.Move(file, Path.Combine(folders.Failed, name), true);
                Log("Moved raw file to formatted_failed");
            }
            catch (Exception moveError)
            {
                Log($"Could not move raw file to formatted_failed: {moveError.Message}");
            }
        }
    }
}
