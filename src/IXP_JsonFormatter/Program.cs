using IXP_JsonFormatter;
using IXP_Shared;

// Converts raw UiPath IXP extraction JSON into a small JSON holding
// just field name, value and confidence for each of the 50 fields.

var folders = FormatterFolders.Load();
var formatter = new JsonFileFormatter(folders);

foreach (var dir in folders.All)
    Directory.CreateDirectory(dir);

Console.WriteLine($"Watching {folders.Input} ... press Ctrl+C to stop.");

while (true)
{
    foreach (var file in Directory.GetFiles(folders.Input, "*.json").Where(FileReadiness.IsReady))
        formatter.ProcessFile(file);

    await Task.Delay(5000);
}
