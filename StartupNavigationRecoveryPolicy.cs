using System;

namespace ChatGPTDesktop;

internal static class StartupNavigationRecoveryPolicy
{
    private const string GatewayHostPrefix = "chat.gateway.";
    private const string GatewayHostSuffix = ".api.openai.com";
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(750),
        TimeSpan.FromSeconds(2)
    ];

    public static int MaximumAutomaticRetries => RetryDelays.Length;

    public static bool IsTransientGatewayRoot(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) || uri == null ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            (!uri.IsDefaultPort && uri.Port != 443))
        {
            return false;
        }

        string host = uri.IdnHost.TrimEnd('.');
        return host.StartsWith(GatewayHostPrefix, StringComparison.OrdinalIgnoreCase) &&
               host.EndsWith(GatewayHostSuffix, StringComparison.OrdinalIgnoreCase) &&
               uri.AbsolutePath == "/" &&
               string.IsNullOrEmpty(uri.Query) &&
               string.IsNullOrEmpty(uri.Fragment);
    }

    public static bool ShouldAutomaticallyRetry(string? value, int httpStatusCode) =>
        httpStatusCode == 404 && IsTransientGatewayRoot(value);

    public static TimeSpan GetRetryDelay(int retryNumber)
    {
        if (retryNumber < 1 || retryNumber > RetryDelays.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(retryNumber));
        }

        return RetryDelays[retryNumber - 1];
    }
}
