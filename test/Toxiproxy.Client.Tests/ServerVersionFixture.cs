namespace Toxiproxy.Client.Tests
{
    public sealed class ServerVersionFixture
    {
        // Ports are mapped to server versions in the Docker compose file
        private const string Host = "localhost";

        [Fact]
        public async Task Client_ShouldThrowException_WhenServerVersionIsNotSupported()
        {
            var ex = await Assert.ThrowsAsync<ToxiproxyException>(
                () => ToxiproxyClient.ConnectAsync(Host, 8512, TestContext.Current.CancellationToken));

            Assert.Contains("Toxiproxy server version is not supported", ex.Message, StringComparison.CurrentCulture);
        }

        [Theory]
        [InlineData(8520, "2.0.0")]
        [InlineData(8574, "2.5.0")]
        public async Task Client_ShouldConnect_WhenServerReturnsPlainTextVersion(int port, string expectedVersion)
        {
            var client = await ToxiproxyClient.ConnectAsync(Host, port, TestContext.Current.CancellationToken);

            Assert.Equal(expectedVersion, client.ServerVersion);
        }
    }
}
