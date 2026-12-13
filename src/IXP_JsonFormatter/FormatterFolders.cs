using Microsoft.Extensions.Configuration;

namespace IXP_JsonFormatter;

// Folder paths from the Folders section of appsettings.json.
public sealed record FormatterFolders(string Input, string Output, string Archive, string Failed)
{
    public string[] All => [Input, Output, Archive, Failed];

    public static FormatterFolders Load()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .Build();

        return new FormatterFolders(
            Input: config["Folders:Input"] ?? @"C:\IXP_POC\output",              // raw IXP JSON
            Output: config["Folders:Output"] ?? @"C:\IXP_POC\formatted",         // formatted JSON, same file name
            Archive: config["Folders:Archive"] ?? @"C:\IXP_POC\archive",         // raw JSON after formatting
            Failed: config["Folders:Failed"] ?? @"C:\IXP_POC\formatted_failed"); // raw JSON that could not be formatted
    }
}
