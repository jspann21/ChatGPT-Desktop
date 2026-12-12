using System.IO;

namespace ChatGPTDesktop;

internal static class BrowserCache
{
    public static bool IsCheckDue(AppSettings settings, DateTime nowUtc) =>
        settings.LastCleanupUtc is not DateTime last || last > nowUtc ||
        nowUtc - last >= TimeSpan.FromDays(settings.PeriodicCleanupDays);

    public static bool ExceedsLimit(string cacheDirectory, long limitBytes)
    {
        if ((File.GetAttributes(cacheDirectory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot measure a redirected cache directory.");

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        long size = 0;
        foreach (var file in new DirectoryInfo(cacheDirectory).EnumerateFiles("*", options))
        {
            size += file.Length;
            if (size > limitBytes) return true;
        }

        return false;
    }
}
