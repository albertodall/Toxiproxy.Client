namespace Toxiproxy.Client.Tests
{
    public sealed class AuthenticationFixture
    {
        // Server started with token authentication, see Docker compose file
        private const string Host = "localhost";
        private const int Port = 8475;
        private const string Token = "test-token";

        [Fact]
        public async Task Client_ShouldSendToken_OnEveryRequest()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var client = await ToxiproxyClient.ConnectAsync(Host, Port, Token, cancellationToken);

            Proxy proxy = await client.ConfigureProxyAsync(cfg =>
            {
                cfg.Name = $"test_proxy_{Guid.NewGuid()}";
                cfg.Listen = "127.0.0.1:11111";
                cfg.Upstream = "example.org:80";
            }, cancellationToken);

            var latency = await proxy.AddLatencyToxicAsync(cfg => cfg.Latency = 100, cancellationToken);
            latency.Latency = 200;
            await proxy.UpdateToxicAsync(latency, cancellationToken);
            Assert.NotNull(await proxy.GetToxicAsync<LatencyToxic>(latency.Name, cancellationToken));
            await proxy.RemoveToxicAsync(latency, cancellationToken);
            await proxy.DisableAsync(cancellationToken);
            await client.ResetAsync(cancellationToken);
            Assert.NotNull(await client.GetProxyAsync(proxy.Name, cancellationToken));
            Assert.NotEmpty(await client.GetProxiesAsync(cancellationToken));
            await client.DeleteProxyAsync(proxy, cancellationToken);
        }

        [Theory]
        [InlineData("", "requires an authentication token")]
        [InlineData("wrong-token", "rejected the authentication token")]
        public async Task Client_ShouldThrowException_WhenTokenIsMissingOrWrong(string token, string expectedMessage)
        {
            var ex = await Assert.ThrowsAsync<ToxiproxyException>(
                () => ToxiproxyClient.ConnectAsync(Host, Port, token, TestContext.Current.CancellationToken));

            Assert.Contains(expectedMessage, ex.Message, StringComparison.CurrentCulture);
        }
    }
}
