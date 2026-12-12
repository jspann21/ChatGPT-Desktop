using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ChatGPTDesktop;

internal sealed class DownloadDestination : IDisposable
{
    private readonly Mutex _reservation;
    public string FilePath { get; }

    private DownloadDestination(string path, Mutex reservation)
    {
        FilePath = path;
        _reservation = reservation;
    }

    internal static bool HasFileInFolderPath(string folder)
    {
        // Missing directories can be created later. The nearest existing ancestor
        // must be a directory, even when the user entered a trailing separator.
        for (string? path = Path.TrimEndingDirectorySeparator(folder); path != null; path = Path.GetDirectoryName(path))
        {
            if (Directory.Exists(path)) return false;
            if (File.Exists(path)) return true;
        }
        return false;
    }

    public static DownloadDestination Reserve(string path, bool userSelected)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath) ?? throw new IOException("Missing download folder.");
        string stem = Path.GetFileNameWithoutExtension(fullPath);
        string extension = Path.GetExtension(fullPath);

        for (int i = 0; i < (userSelected ? 1 : 10_000); i++)
        {
            string candidate = i == 0 ? fullPath : Path.Combine(directory, $"{stem} ({i}){extension}");
            if (!userSelected && Path.Exists(candidate)) continue;

            // WebView2 can overwrite an existing destination and may only create it on
            // completion. Keep a named handle alive across windows until the transfer ends.
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(candidate.ToUpperInvariant())));
            var reservation = new Mutex(false, $"ChatGPTDesktop.Download.{key}",
                new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false }, out bool created);
            if (created && (userSelected || !Path.Exists(candidate)))
                return new DownloadDestination(candidate, reservation);
            reservation.Dispose();
        }

        throw new IOException("No unused download destination is available.");
    }

    public void Dispose() => _reservation.Dispose();
}
