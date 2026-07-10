using ChatGPTDesktop;
using Xunit;

namespace ChatGPTDesktop.SecurityTests;

public sealed class StartupNavigationRecoveryPolicyTests
{
    [Theory]
    [InlineData("https://chat.gateway.unified-42.api.openai.com/")]
    [InlineData("https://chat.gateway.us-east.api.openai.com/")]
    public void GatewayRoot404_IsRetried(string uri)
    {
        Assert.True(StartupNavigationRecoveryPolicy.ShouldAutomaticallyRetry(uri, 404));
    }

    [Theory]
    [InlineData("https://chat.gateway.unified-42.api.openai.com/path", 404)]
    [InlineData("https://chat.gateway.unified-42.api.openai.com/?x=1", 404)]
    [InlineData("https://chat.gateway.unified-42.api.openai.com/", 500)]
    [InlineData("https://evil.example/", 404)]
    [InlineData("https://chat.gateway.unified-42.api.openai.com.evil.example/", 404)]
    public void OtherResponses_AreNotRetried(string uri, int statusCode)
    {
        Assert.False(StartupNavigationRecoveryPolicy.ShouldAutomaticallyRetry(uri, statusCode));
    }

    [Fact]
    public void RetrySchedule_IsShortAndBounded()
    {
        Assert.Equal(3, StartupNavigationRecoveryPolicy.MaximumAutomaticRetries);
        Assert.Equal(TimeSpan.FromMilliseconds(250), StartupNavigationRecoveryPolicy.GetRetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(2), StartupNavigationRecoveryPolicy.GetRetryDelay(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => StartupNavigationRecoveryPolicy.GetRetryDelay(4));
    }
}
