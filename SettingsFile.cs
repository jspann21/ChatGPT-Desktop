using System.IO;
using System.Text;

namespace ChatGPTDesktop;

internal static class SettingsFile
{
    private const int MaximumBytes = 1024 * 1024;

    public static string? Read(string path)
    {
        try
        {
            // Readers may finish using the old file while another window replaces it.
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > MaximumBytes) return null;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public static void Write(string path, string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaximumBytes)
            throw new IOException("Settings are too large to reload.");
        if (Read(path) == json) return;

        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }
}
