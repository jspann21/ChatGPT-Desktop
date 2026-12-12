using System.IO;

namespace ChatGPTDesktop;

internal static class BrowserCache
{
    public static bool IsCheckDue(AppSettings settings, DateTime nowUtc) =>
        settings.LastCleanupUtc is not DateTime last || last > nowUtc ||
        nowUtc - last >= TimeSpan.FromDays(settings.PeriodicCleanupDays);

    // The automatic check can stop as soon as it exceeds its threshold.
    // Storage asks for the full size and cancels the scan when the page is hidden.
    public static long MeasureBytes(string cacheDirectory, long stopAbove, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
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
            cancellationToken.ThrowIfCancellationRequested();
            size += file.Length;
            if (size > stopAbove) break;
        }

        return size;
    }
}
