using System.Runtime.InteropServices;

namespace TarkovLiveMap.IO;

/// <summary>
/// Explicit SHGetKnownFolderPath for Documents (FOLDERID_Documents).
/// </summary>
internal static class KnownFolders
{
    private static readonly Guid FolderIdDocuments = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7");

    public static string GetDocumentsPath()
    {
        var hr = SHGetKnownFolderPath(FolderIdDocuments, 0, nint.Zero, out var pathPtr);
        if (hr != 0 || pathPtr == nint.Zero)
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        try
        {
            return Marshal.PtrToStringUni(pathPtr)
                   ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pathPtr);
        }
    }

    public static string GetEftScreenshotsPath() =>
        Path.Combine(GetDocumentsPath(), "Escape from Tarkov", "Screenshots");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid,
        uint dwFlags,
        nint hToken,
        out nint ppszPath);
}
