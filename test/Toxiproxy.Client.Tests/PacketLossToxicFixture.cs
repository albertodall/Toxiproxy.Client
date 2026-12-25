namespace Toxiproxy.Client.Tests
{
    public sealed class PacketLossToxicFixture : IClassFixture<ToxiproxyFixture>, IAsyncLifetime
    {
        private readonly ToxiproxyClient _client;

        public PacketLossToxicFixture(ToxiproxyFixture fixture)
        {
            _client = fixture.Client;
        }

        [Fact]
        public async Task Should_AddPacketLossToxic()
        {
            Proxy proxy = await CreateProxyAsync();

            PacketLossToxic sut = await proxy.AddPacketLossToxicAsync(cfg =>
            {
                cfg.LossRate = 0.25f;
                cfg.Correlation = 0.5f;
            }, TestContext.Current.CancellationToken);

            var createdToxic = await proxy.GetToxicAsync<PacketLossToxic>(sut.Name, TestContext.Current.CancellationToken);
            Assert.NotNull(createdToxic);
            Assert.Equal(sut.Name, createdToxic.Name);
            Assert.Equal(sut.Type, createdToxic.Type);
            Assert.Equal(0.25f, createdToxic.LossRate);
            Assert.Equal(0.5f, createdToxic.Correlation);
        }

        [Fact]
        public async Task Should_UpdateAttributes_ForPacketLossToxic()
        {
            Proxy proxy = await CreateProxyAsync();

            PacketLossToxic sut = await proxy.AddPacketLossToxicAsync(cfg =>
            {
                cfg.LossRate = 0.1f;
            }, TestContext.Current.CancellationToken);

            sut.LossRate = 0.75f;
            sut.Correlation = 0.2f;
            await proxy.UpdateToxicAsync(sut, TestContext.Current.CancellationToken);

            var updatedToxic = await proxy.GetToxicAsync<PacketLossToxic>(sut.Name, TestContext.Current.CancellationToken);
            Assert.NotNull(updatedToxic);
            Assert.Equal(0.75f, updatedToxic.LossRate);
            Assert.Equal(0.2f, updatedToxic.Correlation);
        }

        [Theory]
        [InlineData(-0.1f)]
        [InlineData(1.1f)]
        public async Task Should_ThrowException_WhenSettingInvalidLossRate_ForPacketLossToxic(float value)
        {
            Proxy proxy = await CreateProxyAsync();

            var ex = await Assert.ThrowsAsync<ToxicConfigurationException>(() =>
                proxy.AddPacketLossToxicAsync(cfg => cfg.LossRate = value, TestContext.Current.CancellationToken));

            Assert.Equal("LossRate", ex.PropertyName);
        }

        [Theory]
        [InlineData(-0.1f)]
        [InlineData(1.1f)]
        public async Task Should_ThrowException_WhenSettingInvalidCorrelation_ForPacketLossToxic(float value)
        {
            Proxy proxy = await CreateProxyAsync();

            var ex = await Assert.ThrowsAsync<ToxicConfigurationException>(() =>
                proxy.AddPacketLossToxicAsync(cfg => cfg.Correlation = value, TestContext.Current.CancellationToken));

            Assert.Equal("Correlation", ex.PropertyName);
        }

        private Task<Proxy> CreateProxyAsync() => _client.ConfigureProxyAsync(cfg =>
        {
            cfg.Name = $"test_proxy_{Guid.NewGuid()}";
            cfg.Listen = "127.0.0.1:11111";
            cfg.Upstream = "example.org:80";
        }, TestContext.Current.CancellationToken);

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync()
        {
            var proxies = await _client.GetProxiesAsync(TestContext.Current.CancellationToken);
            await Task.WhenAll(proxies.Select(p => _client.DeleteProxyAsync(p, TestContext.Current.CancellationToken)));
        }
    }
}
