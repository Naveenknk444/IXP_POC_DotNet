using IXP_POC_DotNet.Configuration;
using IXP_POC_DotNet.Processing;
using IXP_POC_DotNet.UiPath;

// Watches the input folder and sends every PDF through UiPath IXP.

var settings = AppSettings.Load();

using var http = new HttpClient();
var ixp = new IxpClient(http, settings);

// 1. Get a token
try
{
    await ixp.AuthenticateAsync();
}
catch (IxpException e)
{
    Console.WriteLine(e.Message);
    return;
}
Console.WriteLine("Got token.");

// 2. Find the project
var project = await ixp.FindProjectAsync(settings.ProjectNameContains);
if (project is null)
{
    Console.WriteLine($"{settings.ProjectNameContains} project not found.");
    return;
}
Console.WriteLine($"Found project: {project.Name} ({project.Id})");

// Show project details (tags, extractors)
Console.WriteLine(await ixp.GetProjectDetailsAsync(project.Id));

// 3. Watch the input folder and process every PDF that appears
var processor = new PdfProcessor(ixp, project.Id, settings.Folders);
await new InputFolderWatcher(settings.Folders.Input, settings.MaxParallelFiles, processor).RunAsync();
