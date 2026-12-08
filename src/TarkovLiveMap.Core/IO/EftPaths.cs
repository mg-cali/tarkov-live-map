namespace TarkovLiveMap.IO;

/// <summary>
/// Resolves the EFT Screenshots folder via the Documents known folder
/// (Environment.SpecialFolder.MyDocuments uses the Windows known-folder API
/// and respects OneDrive redirection). No username paths are hard-coded.
/// </summary>
public static class EftPaths
{
    public static string GetDocumentsPath() =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public static string GetScreenshotsPath() =>
        Path.Combine(GetDocumentsPath(), "Escape from Tarkov", "Screenshots");
}
