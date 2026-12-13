using IXP_Shared;

namespace IXP_POC_DotNet.Processing;

// Checks the input folder every few seconds and processes every PDF that appears.
public sealed class InputFolderWatcher(string inputFolder, int maxParallelFiles, PdfProcessor processor)
{
    static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(5);

    public async Task RunAsync()
    {
        Console.WriteLine($"Watching {inputFolder}, up to {maxParallelFiles} files at a time ... press Ctrl+C to stop.");

        while (true)
        {
            var files = Directory.GetFiles(inputFolder, "*.pdf")
                .Where(FileReadiness.IsReady)
                .ToList();

            // several files at the same time, limited by maxParallelFiles
            await Parallel.ForEachAsync(files,
                new ParallelOptions { MaxDegreeOfParallelism = maxParallelFiles },
                async (pdf, ct) => await processor.ProcessAsync(pdf));

            await Task.Delay(ScanInterval);
        }
    }
}
