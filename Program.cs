using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .AddUserSecrets<Program>()
    .Build();

var org = config["UiPath:Organization"];
var tenant = config["UiPath:Tenant"];
var baseUrl = $"https://cloud.uipath.com/{org}/{tenant}/du_/api/framework";

using var http = new HttpClient();

// 1. Get a token
var tokenResponse = await http.PostAsync(
    "https://cloud.uipath.com/identity_/connect/token",
    new FormUrlEncodedContent(new Dictionary<string, string>
    {
        ["grant_type"] = "client_credentials",
        ["client_id"] = config["UiPath:ClientId"]!,
        ["client_secret"] = config["UiPath:ClientSecret"]!,
        ["scope"] = "Du.Digitization.Api Du.Extraction.Api"
    }));

var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
if (!tokenResponse.IsSuccessStatusCode)
{
    Console.WriteLine($"Token failed: {tokenJson}");
    return;
}

var token = JsonDocument.Parse(tokenJson).RootElement
    .GetProperty("access_token").GetString();
Console.WriteLine("Got token.");

// 2. List projects
http.DefaultRequestHeaders.Authorization =
    new AuthenticationHeaderValue("Bearer", token);

var projectsJson = await http.GetStringAsync($"{baseUrl}/projects?api-version=1.0");

var project = JsonDocument.Parse(projectsJson).RootElement
    .GetProperty("projects").EnumerateArray()
    .FirstOrDefault(p => p.GetProperty("name").GetString()!
        .Contains("Promissory", StringComparison.OrdinalIgnoreCase));

if (project.ValueKind == JsonValueKind.Undefined)
{
    Console.WriteLine("Promissory project not found.");
    return;
}

var projectId = project.GetProperty("id").GetString();
Console.WriteLine($"Found project: {project.GetProperty("name")} ({projectId})");

// Show project details (tags, extractors) for the next step
var details = await http.GetStringAsync($"{baseUrl}/projects/{projectId}?api-version=1.0");
Console.WriteLine(details);

// 3. Watch the input folder and process every PDF that appears
// how many files to process at the same time (Processing:MaxParallelFiles, default 3)
if (!int.TryParse(config["Processing:MaxParallelFiles"], out var maxParallelFiles) || maxParallelFiles < 1)
    maxParallelFiles = 3;

Console.WriteLine($"Watching C:\\IXP_POC\\input, up to {maxParallelFiles} files at a time ... press Ctrl+C to stop.");

while (true)
{
    var files = Directory.GetFiles(@"C:\IXP_POC\input", "*.pdf")
        .Where(IsReady)
        .ToList();

    // several files at the same time, limited by maxParallelFiles
    await Parallel.ForEachAsync(files,
        new ParallelOptions { MaxDegreeOfParallelism = maxParallelFiles },
        async (pdf, ct) => await ProcessFileAsync(pdf));

    await Task.Delay(5000);
}

// false while a file is still being copied
bool IsReady(string path)
{
    try { using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
    catch (IOException) { return false; }
}

async Task ProcessFileAsync(string pdf)
{
    var name = Path.GetFileName(pdf);
    void Log(string msg) => Console.WriteLine($"[{name}] {msg}");

    Log("Processing");
    try
    {
        // 1. Upload for digitization
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(File.ReadAllBytes(pdf))
        { Headers = { ContentType = new("application/pdf") } }, "File", name);
        var start = await http.PostAsync(
            $"{baseUrl}/projects/{projectId}/digitization/start?api-version=1.0", form);
        start.EnsureSuccessStatusCode();
        var docId = JsonDocument.Parse(await start.Content.ReadAsStringAsync())
            .RootElement.GetProperty("documentId").GetString();

        // 2. Wait for digitization
        while (true)
        {
            var r = await http.GetStringAsync(
                $"{baseUrl}/projects/{projectId}/digitization/result/{docId}?api-version=1.0");
            var status = JsonDocument.Parse(r).RootElement.GetProperty("status").GetString();
            Log($"Digitization: {status}");
            if (status == "Succeeded") break;
            if (status == "Failed") throw new Exception("Digitization failed");
            await Task.Delay(3000);
        }

        // 3. Start extraction
        var body = new StringContent($"{{\"documentId\":\"{docId}\"}}",
            System.Text.Encoding.UTF8, "application/json");
        var ex = await http.PostAsync(
            $"{baseUrl}/projects/{projectId}/extractors/gpt_ixp_4/extraction/start?api-version=1.0", body);
        ex.EnsureSuccessStatusCode();
        var resultUrl = JsonDocument.Parse(await ex.Content.ReadAsStringAsync())
            .RootElement.GetProperty("resultUrl").GetString();

        // 4. Wait for extraction, save JSON
        while (true)
        {
            var r = await http.GetStringAsync(resultUrl);
            var status = JsonDocument.Parse(r).RootElement.GetProperty("status").GetString();
            Log($"Extraction: {status}");
            if (status == "Succeeded")
            {
                var outFile = Path.Combine(@"C:\IXP_POC\output",
                    Path.GetFileNameWithoutExtension(pdf) + ".json");
                File.WriteAllText(outFile, r);
                Log($"Saved: {outFile}");
                break;
            }
            if (status == "Failed") throw new Exception("Extraction failed");
            await Task.Delay(3000);
        }

        // 5. Success → processed
        File.Move(pdf, Path.Combine(@"C:\IXP_POC\processed", name), true);
        Log("Moved to processed");
    }
    catch (Exception e)
    {
        // Any error → failed
        Log($"FAILED: {e.Message}");
        File.Move(pdf, Path.Combine(@"C:\IXP_POC\failed", name), true);
    }
}
