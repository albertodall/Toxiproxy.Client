namespace Toxiproxy.Client.Tests
{
    public sealed class UpdateHttpMethodFixture
    {
        // Ports are mapped to server versions in the Docker compose file
        private const string Host = "localhost";

        [Theory]
        [InlineData(8520, "POST")]  // 2.0.0
        [InlineData(8574, "POST")]  // 2.5.0
        [InlineData(8526, "PATCH")] // 2.6.0
        [InlineData(8474, "PATCH")] // 2.13.0
        public async Task UpdateToxic_ShouldUseHttpMethodSupportedByServer(int port, string expectedMethod)
        {
            var client = await ToxiproxyClient.ConnectAsync(Host, port, TestContext.Current.CancellationToken);
            var proxy = await client.ConfigureProxyAsync(cfg =>
            {
                cfg.Name = $"test_proxy_{Guid.NewGuid()}";
                cfg.Listen = "127.0.0.1:11111";
                cfg.Upstream = "example.org:80";
            }, TestContext.Current.CancellationToken);

            try
            {
                var latencyToxic = await proxy.AddLatencyToxicAsync(cfg => cfg.Latency = 100, TestContext.Current.CancellationToken);
                latencyToxic.Latency = 200;
                await proxy.UpdateToxicAsync(latencyToxic, TestContext.Current.CancellationToken);

                Assert.Equal(expectedMethod, proxy.UpdateHttpMethod.Method);
                var updatedToxic = await proxy.GetToxicAsync<LatencyToxic>(latencyToxic.Name, TestContext.Current.CancellationToken);
                Assert.Equal(200, updatedToxic?.Latency);
            }
            finally
            {
                await client.DeleteProxyAsync(proxy, TestContext.Current.CancellationToken);
            }
        }

        [Theory]
        [InlineData(8520)] // 2.0.0
        [InlineData(8574)] // 2.5.0
        [InlineData(8526)] // 2.6.0
        [InlineData(8474)] // 2.13.0
        public async Task DisableProxy_ShouldWork_WhenProxyHasToxics(int port)
        {
            var client = await ToxiproxyClient.ConnectAsync(Host, port, TestContext.Current.CancellationToken);
            var proxy = await client.ConfigureProxyAsync(cfg =>
            {
                cfg.Name = $"test_proxy_{Guid.NewGuid()}";
                cfg.Listen = "127.0.0.1:11111";
                cfg.Upstream = "example.org:80";
            }, TestContext.Current.CancellationToken);

            try
            {
                await proxy.AddLatencyToxicAsync(cfg => cfg.Latency = 100, TestContext.Current.CancellationToken);
                await proxy.DisableAsync(TestContext.Current.CancellationToken);

                var disabledProxy = await client.GetProxyAsync(proxy.Name, TestContext.Current.CancellationToken);
                Assert.False(disabledProxy?.Enabled);
            }
            finally
            {
                await client.DeleteProxyAsync(proxy, TestContext.Current.CancellationToken);
            }
        }
    }
}
