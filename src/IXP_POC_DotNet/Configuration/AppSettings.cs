using Microsoft.Extensions.Configuration;

namespace IXP_POC_DotNet.Configuration;

// Everything the app reads from appsettings.json and user secrets, in one place.
public sealed record AppSettings(
    string Organization,
    string Tenant,
    string ClientId,
    string ClientSecret,
    string ProjectNameContains,
    string Extractor,
    FolderSettings Folders,
    int MaxParallelFiles)
{
    const int DefaultMaxParallelFiles = 3;

    public string ApiBaseUrl => $"https://cloud.uipath.com/{Organization}/{Tenant}/du_/api/framework";

    public static AppSettings Load()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddUserSecrets<Program>()
            .Build();

        // how many files to process at the same time (Processing:MaxParallelFiles, default 3)
        if (!int.TryParse(config["Processing:MaxParallelFiles"], out var maxParallelFiles) || maxParallelFiles < 1)
            maxParallelFiles = DefaultMaxParallelFiles;

        return new AppSettings(
            Organization: config["UiPath:Organization"]!,
            Tenant: config["UiPath:Tenant"]!,
            ClientId: config["UiPath:ClientId"]!,
            ClientSecret: config["UiPath:ClientSecret"]!,
            ProjectNameContains: config["UiPath:ProjectNameContains"] ?? "Promissory",
            Extractor: config["UiPath:Extractor"] ?? "gpt_ixp_4",
            Folders: new FolderSettings(
                Input: config["Folders:Input"] ?? @"C:\IXP_POC\input",
                Output: config["Folders:Output"] ?? @"C:\IXP_POC\output",
                Processed: config["Folders:Processed"] ?? @"C:\IXP_POC\processed",
                Failed: config["Folders:Failed"] ?? @"C:\IXP_POC\failed"),
            MaxParallelFiles: maxParallelFiles);
    }
}

public sealed record FolderSettings(string Input, string Output, string Processed, string Failed);
