using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using IXP_POC_DotNet.Configuration;

namespace IXP_POC_DotNet.UiPath;

public sealed record IxpProject(string Id, string Name);

public sealed class IxpException(string message) : Exception(message);

// All calls to the UiPath IXP (Document Understanding framework) API.
public sealed class IxpClient(HttpClient http, AppSettings settings)
{
    const string TokenUrl = "https://cloud.uipath.com/identity_/connect/token";
    const string Scope = "Du.Digitization.Api Du.Extraction.Api";
    const string ApiVersion = "api-version=1.0";
    static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    readonly string _baseUrl = settings.ApiBaseUrl;

    // Gets a token and uses it for every later call.
    public async Task AuthenticateAsync()
    {
        var response = await http.PostAsync(TokenUrl,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
                ["scope"] = Scope
            }));

        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new IxpException($"Token failed: {json}");

        using var doc = JsonDocument.Parse(json);
        var token = doc.RootElement.GetProperty("access_token").GetString();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    // First project whose name contains the given text, or null.
    public async Task<IxpProject?> FindProjectAsync(string nameContains)
    {
        var json = await http.GetStringAsync($"{_baseUrl}/projects?{ApiVersion}");
        using var doc = JsonDocument.Parse(json);

        foreach (var project in doc.RootElement.GetProperty("projects").EnumerateArray())
        {
            var name = project.GetProperty("name").GetString()!;
            if (name.Contains(nameContains, StringComparison.OrdinalIgnoreCase))
                return new IxpProject(project.GetProperty("id").GetString()!, name);
        }

        return null;
    }

    // Raw project details JSON (tags, extractors).
    public Task<string> GetProjectDetailsAsync(string projectId) =>
        http.GetStringAsync($"{_baseUrl}/projects/{projectId}?{ApiVersion}");

    // Uploads the PDF for digitization and returns its documentId.
    public async Task<string> StartDigitizationAsync(string projectId, string pdfPath)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(File.ReadAllBytes(pdfPath))
        { Headers = { ContentType = new("application/pdf") } }, "File", Path.GetFileName(pdfPath));

        var response = await http.PostAsync(
            $"{_baseUrl}/projects/{projectId}/digitization/start?{ApiVersion}", form);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("documentId").GetString()!;
    }

    public Task WaitForDigitizationAsync(string projectId, string documentId, Action<string> log) =>
        WaitForSuccessAsync(
            $"{_baseUrl}/projects/{projectId}/digitization/result/{documentId}?{ApiVersion}",
            "Digitization", log);

    // Starts extraction and returns the URL to poll for the result.
    public async Task<string> StartExtractionAsync(string projectId, string documentId)
    {
        var body = new StringContent($"{{\"documentId\":\"{documentId}\"}}",
            Encoding.UTF8, "application/json");
        var response = await http.PostAsync(
            $"{_baseUrl}/projects/{projectId}/extractors/{settings.Extractor}/extraction/start?{ApiVersion}", body);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("resultUrl").GetString()!;
    }

    // Returns the raw extraction result JSON.
    public Task<string> WaitForExtractionAsync(string resultUrl, Action<string> log) =>
        WaitForSuccessAsync(resultUrl, "Extraction", log);

    // Polls the URL until its status is Succeeded, then returns the response JSON.
    async Task<string> WaitForSuccessAsync(string url, string stage, Action<string> log)
    {
        while (true)
        {
            var json = await http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var status = doc.RootElement.GetProperty("status").GetString();
            log($"{stage}: {status}");

            if (status == "Succeeded") return json;
            if (status == "Failed") throw new Exception($"{stage} failed");
            await Task.Delay(PollInterval);
        }
    }
}
