using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Toxiproxy.Client
{
    /// <summary>
    /// Client that interacts with a Toxiproxy server.
    /// </summary>
    /// <remarks>
    /// Supports Toxiproxy servers from version 2.0.0 onwards.
    /// </remarks>
    public sealed class ToxiproxyClient
    {
        private static readonly Version MinimumSupportedVersion = new("2.0.0");

        private readonly string _authToken;

        private ToxiproxyClient(string baseUrl, string authToken)
        {
            BaseUrl = baseUrl;
            _authToken = authToken.Trim();
        }

        /// <summary>
        /// Connects to a Toxiproxy server at the specified address and port.
        /// </summary>
        /// <param name="hostName">The hostname of the Toxiproxy server. Defaults to "localhost".</param>
        /// <param name="port">The port number of the Toxiproxy server. Defaults to 8474.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The <see cref="ToxiproxyClient"/> instance that interacts with the connected server.</returns>
        /// <exception cref="JsonException">Thrown if there are issues in detecting the server version.</exception>
        /// <exception cref="ToxiproxyException">Thrown if the connection to the Toxiproxy server fails or if the server version is not supported.</exception>
        public static Task<ToxiproxyClient> ConnectAsync(string hostName = "localhost", int port = 8474, CancellationToken cancellationToken = default)
        {
            return ConnectAsync(hostName, port, string.Empty, cancellationToken);
        }

        /// <summary>
        /// Connects to a Toxiproxy server that requires token authentication.
        /// </summary>
        /// <param name="hostName">The hostname of the Toxiproxy server.</param>
        /// <param name="port">The port number of the Toxiproxy server.</param>
        /// <param name="authToken">The token the server was started with, through the <c>TOXIPROXY_AUTH_TOKEN</c> variable. If blank, no token is sent.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The <see cref="ToxiproxyClient"/> instance that interacts with the connected server.</returns>
        /// <exception cref="JsonException">Thrown if there are issues in detecting the server version.</exception>
        /// <exception cref="ToxiproxyException">Thrown if the connection or the authentication fails, or if the server version is not supported.</exception>
        /// <remarks>
        /// Token authentication is available from Toxiproxy 2.13.0. The token is sent unencrypted over HTTP.
        /// </remarks>
        public static async Task<ToxiproxyClient> ConnectAsync(string hostName, int port, string authToken, CancellationToken cancellationToken = default)
        {
            string baseUrl = $"http://{hostName}:{port}";
            var client = new ToxiproxyClient(baseUrl, authToken);

            try
            {
                var response = await client.SendAsync(HttpMethod.Get, "/version", cancellationToken: cancellationToken);
                response.EnsureSuccessStatusCode();

                var serverVersion = ParseServerVersion(await response.Content.ReadAsStringAsync());

                client.ServerVersion = (serverVersion, MinimumSupportedVersion) switch
                {
                    (null, _) => throw new JsonException("Failed to deserialize server version data."),
                    (Version current, Version supported) 
                        when current < supported => throw new ToxiproxyException($"Toxiproxy server version is not supported. Minimum supported version is {MinimumSupportedVersion}."),
                    (Version current, _) => current.ToString()
                };
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Unable to connect to Toxiproxy server at {baseUrl}.", ex);
            }

            return client;
        }

        /// <summary>
        /// URL of the Toxiproxy server we are connected to.
        /// </summary>
        public string BaseUrl { get; private set; }

        /// <summary>
        /// Version of the Toxiproxy server we are connected to.
        /// </summary>
        public string ServerVersion { get; private set; } = string.Empty;

        /// <summary>
        /// HttpClient instance used for all communications with the Toxiproxy server.
        /// </summary>
        /// <remarks>
        /// <see href="https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/http/httpclient-guidelines"/>
        /// </remarks>
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        /// <summary>
        /// Configures a new proxy on the Toxiproxy server.
        /// </summary>
        /// <param name="config">Proxy configuration.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The configured proxy.</returns>
        public async Task<Proxy> ConfigureProxyAsync(Action<Proxy> config, CancellationToken cancellationToken = default)
        {
            var newProxy = new Proxy(this);
            config(newProxy);
            newProxy.EnsureConfigurationIsValid();

            try
            {
                var json = JsonSerializer.Serialize(newProxy.GetConfiguration(), JsonOptions.Default);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await SendAsync(HttpMethod.Post, "/proxies", content, cancellationToken);
                if (response.StatusCode == HttpStatusCode.Conflict)
                {
                    throw new ToxiproxyException($"Proxy with name '{newProxy.Name}' already exists");
                }
                response.EnsureSuccessStatusCode();

                return newProxy;
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Failed to create proxy '{newProxy.Name}'", ex);
            }
        }

        /// <summary>
        /// Retrieves the list of proxies configured on the server.
        /// </summary>
        /// <returns>An list of <see cref="Proxy"/> objects representing the proxies retrieved from the server.</returns>
        /// <exception cref="JsonException">Thrown if there are response deserialization issues.</exception>
        /// <exception cref="ToxiproxyException">Thrown if there is an error while connecting to the server.</exception>
        public async Task<IReadOnlyList<Proxy>> GetProxiesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await SendAsync(HttpMethod.Get, "/proxies", cancellationToken: cancellationToken);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var proxies = JsonSerializer.Deserialize<Dictionary<string, ProxyConfiguration>>(json, JsonOptions.Default);
                if (proxies is null)
                {
                    throw new JsonException("Failed to deserialize proxies data.");
                }

                return [..proxies.Select(kvp => new Proxy(this, kvp.Value))];
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Failed to retrieve proxies from server {BaseUrl}.", ex);
            }
        }

        /// <summary>
        /// Retrieves a proxy from the server.
        /// </summary>
        /// <param name="name">The name of the proxy to retrieve.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A <see cref="Proxy"/> object representing the proxy configuration if found, or <see langword="null"/> if the proxy does not exist.</returns>
        /// <exception cref="JsonException">Thrown if there are response deserialization issues.</exception>
        /// <exception cref="ToxiproxyException">Thrown if there is an error while connecting to the server.</exception>
        public async Task<Proxy?> GetProxyAsync(string name, CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await SendAsync(HttpMethod.Get, $"/proxies/{name}", cancellationToken: cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var proxyConfiguration = JsonSerializer.Deserialize<ProxyConfiguration>(json, JsonOptions.Default);

                return proxyConfiguration is null 
                    ? throw new JsonException("Failed to deserialize proxy data.") 
                    : new Proxy(this, proxyConfiguration);
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Failed to retrieve proxy '{name}' from server {BaseUrl}", ex);
            }
        }

        /// <summary>
        /// Deletes the specified proxy from the server.
        /// </summary>
        /// <param name="proxy">The <see cref="Proxy"/> to delete.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="ToxiproxyException">Thrown if the server cannot be reached or the proxy cannot be deleted.</exception>
        public async Task DeleteProxyAsync(Proxy proxy, CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await SendAsync(HttpMethod.Delete, $"/proxies/{proxy.Name}", cancellationToken: cancellationToken);
                response.EnsureSuccessStatusCode();
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Failed to delete proxy '{proxy.Name}' from server {BaseUrl}", ex);
            }
        }

        /// <summary>
        /// Resets the Toxiproxy server calling the designated endpoint.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="ToxiproxyException">Thrown if the connection to the Toxiproxy server fails.</exception>
        /// <remarks>
        /// "Reset" means enabling all active proxies and removing all active toxics.
        /// </remarks>
        public async Task ResetAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var response = await SendAsync(HttpMethod.Post, "/reset", cancellationToken: cancellationToken);
                response.EnsureSuccessStatusCode();
            }
            catch (HttpRequestException ex)
            {
                throw new ToxiproxyException($"Failed to reset Toxiproxy server at {BaseUrl}", ex);
            }
        }

        /// <summary>
        /// Parses the version returned by the server: servers below 2.6.0 send plain text instead of JSON,
        /// while 2.6.0 appends a literal "\n" to the JSON.
        /// </summary>
        private static Version? ParseServerVersion(string body)
        {
            if (body.StartsWith("{", StringComparison.Ordinal))
            {
                var json = body.Substring(0, body.LastIndexOf('}') + 1);
                return JsonSerializer.Deserialize<Version>(json, JsonOptions.Default);
            }

            return Version.TryParse(body, out var version) ? version : null;
        }

        /// <summary>
        /// Sends a request to the server. The token is set per request because the HttpClient is shared by all instances.
        /// </summary>
        internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null, CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(method, $"{BaseUrl}{path}") 
            { 
                Content = content 
            };

            if (_authToken.Length > 0)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _authToken);
            }

            var response = await HttpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new ToxiproxyException(_authToken.Length == 0
                    ? $"Toxiproxy server at {BaseUrl} requires an authentication token."
                    : $"Toxiproxy server at {BaseUrl} rejected the authentication token.");
            }

            return response;
        }
    }
}
