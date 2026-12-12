using System;
using System.Collections.Generic;
using System.IO;

namespace ChatGPTDesktop;

internal static class WebSecurityPolicy
{
    private const int MaximumDownloadNameLength = 180;
    private static readonly string[] TrustedDomains = ["chatgpt.com", "openai.com"];
    private static readonly HashSet<string> PotentiallyExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".application", ".appinstaller", ".appref-ms", ".bat", ".chm", ".cmd", ".com", ".cpl",
        ".diagcab", ".docm", ".exe", ".gadget", ".hta", ".htm", ".html", ".inf", ".ins", ".iso",
        ".jar", ".js", ".jse", ".library-ms", ".lnk", ".msc", ".msi", ".msp", ".mst", ".pif",
        ".pptm", ".ps1", ".reg", ".scf", ".scr", ".sct", ".search-ms", ".settingcontent-ms",
        ".svg", ".sys", ".url", ".vb", ".vbe", ".vbs", ".website", ".ws", ".wsc", ".wsf",
        ".wsh", ".xll", ".xlsm"
    };
    private static readonly HashSet<string> ReservedWindowsFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"
    };

    public static bool IsTrustedHttpsUri(string? value) =>
        TryCreateAbsoluteUri(value, out Uri? uri) && uri != null && IsTrustedHttpsUri(uri);

    public static bool IsTrustedHttpsUri(Uri uri)
    {
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            (!uri.IsDefaultPort && uri.Port != 443) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv6))
        {
            return false;
        }

        string host = uri.IdnHost.TrimEnd('.');
        foreach (string domain in TrustedDomains)
        {
            if (host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith('.' + domain, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryGetSafeExternalHttpsUri(string? value, out Uri? uri)
    {
        if (!TryCreateAbsoluteUri(value, out uri) || uri == null ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            (!uri.IsDefaultPort && uri.Port != 443) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv6))
        {
            uri = null;
            return false;
        }

        return true;
    }

    public static bool IsPotentiallyExecutableDownload(string path) =>
        PotentiallyExecutableExtensions.Contains(Path.GetExtension(path));

    internal static bool IsReservedWindowsName(string name)
    {
        // Windows checks device names before the first dot, even with multiple extensions.
        int dot = name.IndexOf('.');
        return ReservedWindowsFileNames.Contains((dot < 0 ? name : name[..dot]).TrimEnd(' '));
    }

    public static string SanitizeDownloadFileName(string? suggestedPath)
    {
        string fileName = Path.GetFileName(suggestedPath) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(fileName)) return "download";

        foreach (char invalidCharacter in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidCharacter, '_');
        }

        fileName = fileName.Trim().TrimEnd('.', ' ');
        if (fileName.Length == 0) return "download";

        if (IsReservedWindowsName(fileName))
        {
            fileName = '_' + fileName;
        }

        if (fileName.Length <= MaximumDownloadNameLength) return fileName;

        string extension = Path.GetExtension(fileName);
        string stem = Path.GetFileNameWithoutExtension(fileName);
        // Preserve the real extension when it fits. Never expose an earlier extension
        // by simply dropping an oversized suffix.
        if (extension.Length > MaximumDownloadNameLength - "download".Length)
            extension = ".download";
        int length = Math.Min(stem.Length, MaximumDownloadNameLength - extension.Length);
        if (length > 0 && char.IsHighSurrogate(stem[length - 1])) length--;
        stem = stem[..length].TrimEnd('.', ' ');
        if (stem.Length == 0) stem = "download";
        if (ReservedWindowsFileNames.Contains(stem)) stem = '_' + stem;
        return stem + extension;
    }

    private static bool TryCreateAbsoluteUri(string? value, out Uri? uri)
    {
        uri = null;
        return !string.IsNullOrWhiteSpace(value) &&
               Uri.TryCreate(value, UriKind.Absolute, out uri) &&
               uri != null &&
               !string.IsNullOrWhiteSpace(uri.Host);
    }
}
