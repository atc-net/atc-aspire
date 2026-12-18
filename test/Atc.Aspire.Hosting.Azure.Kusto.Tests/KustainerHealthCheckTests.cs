namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

public sealed class KustainerHealthCheckTests
{
    [Theory]
    [InlineData("http://localhost:1234", "http://127.0.0.1:1234", null)]
    [InlineData("http://LocalHost:1234;Initial Catalog=TestDb", "http://127.0.0.1:1234", "TestDb")]
    [InlineData("http://127.0.0.1:1234", "http://127.0.0.1:1234", null)]
    [InlineData("http://kusto.example:1234", "http://kusto.example:1234", null)]
    public void CreateConnectionStringBuilderUsesIPv4LoopbackForLocalhost(
        string connectionString,
        string expectedDataSource,
        string? expectedDatabase)
    {
        // Act
        var kcsb = KustoHostingExtensions.CreateConnectionStringBuilder(connectionString);

        // Assert
        Assert.Equal(expectedDataSource, kcsb.DataSource);

        if (expectedDatabase is not null)
        {
            Assert.Equal(expectedDatabase, kcsb.InitialCatalog);
        }
    }

    [Fact]
    public async Task HealthCheckReachesEndpointThatOnlyListensOnIPv4Loopback()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        // [::1] on the same port is bound but not listening, so IPv6 connects are refused, as for an emulator that
        // only answers on IPv4 while localhost also resolves to ::1.
        using var ipv6Blocker = TryBindIPv6Loopback(port);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        var accepted = AcceptAndRespondAsync(listener, cts.Token);

        var healthCheck = new KustainerHealthCheck(
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"),
            isClusterCheck: true);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cts.Token);

        // Assert: the request reached the IPv4-only endpoint; it answers 400, so the check is unhealthy.
        await accepted;
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    private static Socket? TryBindIPv6Loopback(int port)
    {
        if (!Socket.OSSupportsIPv6)
        {
            return null;
        }

        var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);

        try
        {
            socket.Bind(new IPEndPoint(IPAddress.IPv6Loopback, port));
            return socket;
        }
        catch (SocketException)
        {
            socket.Dispose();
            return null;
        }
    }

    private static async Task AcceptAndRespondAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = client.GetStream();

        var buffer = new byte[4096];
        var request = new StringBuilder();
        while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        await stream.WriteAsync("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellationToken);
    }
}