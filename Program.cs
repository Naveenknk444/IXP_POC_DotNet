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