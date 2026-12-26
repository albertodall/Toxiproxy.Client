# Toxiproxy.Client

[![NuGet](https://img.shields.io/nuget/v/Toxiproxy.Client)](https://www.nuget.org/packages/Toxiproxy.Client)
![Build status](https://img.shields.io/github/check-runs/albertodall/Toxiproxy.Client/main?label=build&nameFilter=Toxiproxy.Client%20%28Build%20and%20test%20Build%20library%20and%20run%20tests%29)

A [.NET Standard 2.0](https://learn.microsoft.com/en-us/dotnet/standard/net-standard?tabs=net-standard-2-0) library for interacting with [Shopify's Toxiproxy](https://github.com/Shopify/toxiproxy), a TCP proxy for simulating network conditions and chaos testing.  

## About

_Toxiproxy.Client_ provides a simple and intuitive .NET interface for communicating with the [Toxiproxy HTTP API](https://github.com/Shopify/toxiproxy?tab=readme-ov-file#http-api). This library enables you to test your application's resilience by simulating various network failure scenarios such as latency, timeouts, bandwidth limitations, and connection failures.

### What is Toxiproxy?

Toxiproxy is a framework specifically designed for testing, CI, and development environments that allows you to simulate network conditions deterministically. It helps you prove with tests that your application doesn't have single points of failure by introducing controlled "toxics" into your network connections.

### Key Features

- **Network Simulation**: Simulate various network conditions including latency, timeouts, bandwidth limits, and connection drops.
- **Dynamic Configuration**: Add, remove, and configure network conditions on the fly via HTTP API.
- **Testing & CI Ready**: Built specifically for automated testing environments.
- **Resilience Testing**: Verify your application can handle real-world network failures.

### Toxics

[This is the list](https://github.com/Shopify/toxiproxy?tab=readme-ov-file#toxics) of all supported toxics, together with all the meaningful parameters for each toxic.

## Installation

Install via NuGet Package Manager:

```powershell
Install-Package Toxiproxy.Client
```

Or via .NET CLI:

```bash
dotnet add package Toxiproxy.Client
```

## Usage

### Prerequisites

You need a Toxiproxy server running. Download it from the [official releases page](https://github.com/Shopify/toxiproxy/releases) or spin up a Docker container:

```bash
docker run -d -p 8474:8474 -p 11433:11433 -p 16379:16379 ghcr.io/shopify/toxiproxy:latest
```

Port `8474` is the Toxiproxy HTTP API; the other ones are used by the proxies in the examples below. Publish one port for each proxy you need to reach from outside the container.

The library supports Toxiproxy server from version 2.0.0 onwards.

### Creating a client connection to the server

First of all you need to create an instance of the `ToxiproxyClient` object, that allows the interaction with the server.
By default the client connects to the instance running on `localhost` on port `8474`.

```csharp
ToxiproxyClient client = await ToxiproxyClient.ConnectAsync();
```

otherwise, you can pass specific _hostname_ and _port_ parameters of the server you want to connect to:

```csharp
ToxiproxyClient client = await ToxiproxyClient.ConnectAsync("my-toxiproxy.domain.local", 8474);
```

### Authentication

From version 2.13.0, a Toxiproxy server started with the `TOXIPROXY_AUTH_TOKEN` environment variable requires that token on every request. Pass it when connecting:

```csharp
ToxiproxyClient client = await ToxiproxyClient.ConnectAsync("my-toxiproxy.domain.local", 8474, "my-token");
```

The token travels unencrypted over HTTP, so use it on trusted networks only.

### Creating a proxy on the server

Once you have a client connection, you can use Toxiproxy to proxy another service on the network.  
This example creates a proxy in front of a [MSSQL Server](https://www.microsoft.com/sql-server) running on the same network:

```csharp
Proxy mssqlProxy = await client.ConfigureProxyAsync(cfg =>
{
    cfg.Name = "mssql_proxy";
    cfg.Listen = "0.0.0.0:11433";
    cfg.Upstream = "mssql.domain.local:1433";
});
```

It's possible to create more than one proxy on the same server; in general, you create a proxy for each service you need to test.  
This example adds a proxy for a [Redis](https://redis.io/) server running on the same network:

```csharp
Proxy redisProxy = await client.ConfigureProxyAsync(cfg =>
{
    cfg.Name = "redis_proxy";
    cfg.Listen = "0.0.0.0:16379";
    cfg.Upstream = "redis.domain.local:6379";
});
```

It's possible to simulate a service unavailability by disabling the service's proxy:

```csharp
await redisProxy.DisableAsync();
```

or bring it back up:

```csharp
await redisProxy.EnableAsync();
```

### Retrieving proxies

You can get all the proxies configured on the server, or a single one by name:

```csharp
IReadOnlyList<Proxy> proxies = await client.GetProxiesAsync();

Proxy? proxy = await client.GetProxyAsync("redis_proxy"); // null if it does not exist
```

The toxics active on a retrieved proxy are listed in its `Toxics` property.

### Adding toxics

Once we have a proxy configured, we can add _toxics_ to it, and tamper the connection in some way.  
This example adds a [latency](https://github.com/Shopify/toxiproxy#latency) toxic to the MSSQL proxy, so to simulate a 1s network latency while interacting with it:

```csharp
LatencyToxic latency = await mssqlProxy.AddLatencyToxicAsync(cfg => 
{ 
    cfg.Latency = 1000;
    cfg.Jitter = 10;
});
```

Here we're adding a [timeout](https://github.com/Shopify/toxiproxy#timeout) toxic to the Redis proxy, so to simulate a network timeout after 1 second:

```csharp
TimeoutToxic timeout = await redisProxy.AddTimeoutToxicAsync(cfg =>
{
    cfg.Timeout = 1000;
});
```

Toxics can work either **upstream** or **downstream**; if not specified, a toxic works downstream by default.  
In this example we add a [bandwidth](https://github.com/Shopify/toxiproxy#bandwidth) toxic to the MSSQL proxy, so to limit the upstream bandwidth to 10 KB/s:

```csharp
BandwidthToxic bandwidth = await mssqlProxy.AddBandwidthToxicAsync(cfg =>
{
    cfg.Rate = 10;
    cfg.Stream = ToxicDirection.Upstream;
});
```

The other supported toxics are added the same way:

```csharp
// Delays the closing of the TCP socket by 500 ms
SlowCloseToxic slowClose = await redisProxy.AddSlowCloseToxicAsync(cfg =>
{
    cfg.Delay = 500;
});

// Slices data into packets of 64 +/- 32 bytes, delayed by 10 microseconds each
SlicerToxic slicer = await redisProxy.AddSlicerToxicAsync(cfg =>
{
    cfg.AverageSize = 64;   // must be set before SizeVariation
    cfg.SizeVariation = 32;
    cfg.Delay = 10;
});

// Closes the connection after 1024 bytes have been transmitted
LimitDataToxic limitData = await redisProxy.AddLimitDataToxicAsync(cfg =>
{
    cfg.Bytes = 1024;
});

// Resets the TCP connection after 2 seconds
ResetPeerToxic resetPeer = await redisProxy.AddResetPeerToxicAsync(cfg =>
{
    cfg.Timeout = 2000;
});

// Drops 10% of the data chunks, plus 30% more after a dropped one (requires server 2.13.0 or later)
PacketLossToxic packetLoss = await redisProxy.AddPacketLossToxicAsync(cfg =>
{
    cfg.LossRate = 0.1f;
    cfg.Correlation = 0.3f;
});
```

Every toxic also has a `Name`, which must be unique within its proxy, and a `Toxicity`, the probability (from `0.0` to `1.0`, the default) that it is applied to a connection.

### Reading and updating toxics

A toxic can be read from the server by name, then changed and sent back:

```csharp
LatencyToxic? current = await mssqlProxy.GetToxicAsync<LatencyToxic>(latency.Name); // null if it does not exist

if (current is not null)
{
    current.Latency = 2000;
    await mssqlProxy.UpdateToxicAsync(current);
}
```

### Removing toxics

Toxics on a proxy can be removed this way:

```csharp
await redisProxy.RemoveToxicAsync(timeout);
```

In this example, we remove the [timeout](https://github.com/Shopify/toxiproxy#timeout) toxic from the Redis proxy.

### Removing proxies

Proxies configured on a server can be removed this way:

```csharp
await client.DeleteProxyAsync(redisProxy);
await client.DeleteProxyAsync(mssqlProxy);
```

### Reset server

If you need to reset the Toxiproxy server configuration, you can use:

```csharp
await client.ResetAsync();
```

When you _reset_ a server, you enable all proxies on the server and remove all active toxics on all proxies.

### Handling errors

Errors raised by the library derive from `ToxiproxyException`, for example when the server is unreachable or a proxy with the same name already exists.  
Invalid settings raise `ProxyConfigurationException` or `ToxicConfigurationException`, whose `PropertyName` tells which value is wrong:

```csharp
try
{
    await redisProxy.AddLatencyToxicAsync(cfg => cfg.Latency = -1);
}
catch (ToxicConfigurationException ex)
{
    Console.WriteLine($"{ex.PropertyName}: {ex.Message}");
}
```

## Code sample

In the [sample](https://github.com/albertodall/Toxiproxy.Client/tree/main/sample) folder you can find a usage example of this library.  
The sample consists in proxying a [Redis](https://redis.io/) instance through Toxiproxy, and reading values from it while Toxiproxy tampers the connection.  
Both Toxiproxy and Redis are set up using containers.

### Code sample prerequisites

- [Docker](https://www.docker.com/)
- [.NET SDK 10.0](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

### Running the sample

```bash
cd sample
docker compose up -d
dotnet toxiproxy-client-sample.cs
docker compose down
```

## Development and Release

Check the [Project's wiki](../../wiki/1.-Development-and-Release-Strategy).
