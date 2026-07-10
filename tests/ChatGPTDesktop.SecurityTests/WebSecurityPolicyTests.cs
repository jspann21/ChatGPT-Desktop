using ChatGPTDesktop;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace ChatGPTDesktop.SecurityTests;

public sealed class WebSecurityPolicyTests
{
    [Theory]
    [InlineData("https://chatgpt.com/")]
    [InlineData("https://auth.openai.com/login")]
    [InlineData("https://a.b.chatgpt.com/path")]
    public void TrustedOrigins_AcceptOnlyRealDomainBoundaries(string uri)
    {
        Assert.True(WebSecurityPolicy.IsTrustedHttpsUri(uri));
    }

    [Theory]
    [InlineData("http://chatgpt.com/")]
    [InlineData("https://evilchatgpt.com/")]
    [InlineData("https://chatgpt.com.evil.example/")]
    [InlineData("https://chatgpt.com@evil.example/")]
    [InlineData("https://chatgpt.com:8443/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public void TrustedOrigins_RejectLookalikesAndUnsafeSchemes(string uri)
    {
        Assert.False(WebSecurityPolicy.IsTrustedHttpsUri(uri));
    }

    [Theory]
    [InlineData("https://example.com/path", true)]
    [InlineData("http://example.com/path", false)]
    [InlineData("mailto:test@example.com", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("https://example.com:444/", false)]
    public void ExternalLinks_AllowOnlyStandardHttps(string uri, bool expected)
    {
        Assert.Equal(expected, WebSecurityPolicy.TryGetSafeExternalHttpsUri(uri, out _));
    }

    [Theory]
    [InlineData("..\\..\\payload.exe", "payload.exe")]
    [InlineData("CON", "_CON")]
    [InlineData("report.pdf. ", "report.pdf")]
    [InlineData("", "download")]
    public void DownloadNames_AreSafeLeafNames(string input, string expected)
    {
        Assert.Equal(expected, WebSecurityPolicy.SanitizeDownloadFileName(input));
    }

    [Theory]
    [InlineData("invoice.pdf.exe", true)]
    [InlineData("script.ps1", true)]
    [InlineData("photo.png", false)]
    public void ExecutableDownloads_AreDetected(string path, bool expected)
    {
        Assert.Equal(expected, WebSecurityPolicy.IsPotentiallyExecutableDownload(path));
    }

    [Fact]
    public void PrivateDataDirectory_HasNoInheritedAccessRules()
    {
        string path = Path.Combine(Path.GetTempPath(), "ChatGPTDesktop.SecurityTests", Guid.NewGuid().ToString("N"));
        try
        {
            LocalDataSecurity.EnsurePrivateDirectory(path);
            DirectorySecurity security = new DirectoryInfo(path).GetAccessControl();
            AuthorizationRuleCollection rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier));

            Assert.NotEmpty(rules.Cast<FileSystemAccessRule>());
            Assert.All(rules.Cast<FileSystemAccessRule>(), rule =>
            {
                Assert.False(rule.IsInherited);
                Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            });
        }
        finally
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }
}
