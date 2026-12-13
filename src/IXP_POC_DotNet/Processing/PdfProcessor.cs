using IXP_POC_DotNet.Configuration;
using IXP_POC_DotNet.UiPath;

namespace IXP_POC_DotNet.Processing;

// Takes one PDF through IXP: digitize, extract, save the JSON, move the PDF.
public sealed class PdfProcessor(IxpClient ixp, string projectId, FolderSettings folders)
{
    public async Task ProcessAsync(string pdf)
    {
        var name = Path.GetFileName(pdf);
        void Log(string msg) => Console.WriteLine($"[{name}] {msg}");

        Log("Processing");
        try
        {
            var documentId = await ixp.StartDigitizationAsync(projectId, pdf);
            await ixp.WaitForDigitizationAsync(projectId, documentId, Log);

            var resultUrl = await ixp.StartExtractionAsync(projectId, documentId);
            var resultJson = await ixp.WaitForExtractionAsync(resultUrl, Log);

            var outFile = Path.Combine(folders.Output, Path.GetFileNameWithoutExtension(pdf) + ".json");
            File.WriteAllText(outFile, resultJson);
            Log($"Saved: {outFile}");

            // Success → processed
            File.Move(pdf, Path.Combine(folders.Processed, name), true);
            Log("Moved to processed");
        }
        catch (Exception e)
        {
            // Any error → failed
            Log($"FAILED: {e.Message}");
            File.Move(pdf, Path.Combine(folders.Failed, name), true);
        }
    }
}
