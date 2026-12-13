namespace IXP_Shared;

public static class FileReadiness
{
    // false while a file is still being copied or written
    public static bool IsReady(string path)
    {
        try { using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
        catch (IOException) { return false; }
    }
}
