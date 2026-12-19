namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

public sealed class KustainerHealthCheckTests
{
    [Theory]
    [InlineData("http://localhost:1234", "http://127.0.0.1:1234", null)]
    [InlineData("http://LocalHost:1234;Initial Catalog=TestDb", "http://127.0.0.1:1234", "TestDb")]
    [InlineData("http://127.0.0.1:1234", "http://127.0.0.1:1234", null)]
    [InlineData("https://kusto.example:1234", "https://kusto.example:1234", null)]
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
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"));

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cts.Token);

        // Assert: the request reached the IPv4-only endpoint; it answers 400, so the check is unhealthy.
        await accepted;
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task EmulatorHealthCheckIsUnhealthyWhileTheDefaultDatabaseCannotBeQueried()
    {
        // Arrange: a fake emulator that answers .show version, but not yet queries against NetDefaultDB, as the
        // emulator does for a while after it starts.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        var serving = ServeEmulatorWithoutDefaultDatabaseAsync(listener, cts.Token);

        var appBuilder = DistributedApplication.CreateBuilder();
        var kusto = appBuilder
            .AddKustainer()
            .WithEndpoint("http", e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", port));

        await using var app = appBuilder.Build();
        await appBuilder.Eventing.PublishAsync(new ConnectionStringAvailableEvent(kusto.Resource, app.Services), cts.Token);

        var healthCheckKey = kusto.Resource.Annotations.OfType<HealthCheckAnnotation>().Single().Key;

        // Act
        var report = await app.Services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == healthCheckKey, cts.Token);

        // Assert
        var entry = Assert.Single(report.Entries).Value;
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal("The database 'NetDefaultDB' can't be queried yet.", entry.Description);
        Assert.Null(entry.Exception);

        await cts.CancelAsync();
        await serving;
    }

    [Fact]
    public async Task HealthCheckIsUnhealthyWithoutExceptionWhenItIsCancelled()
    {
        // Arrange: the listener never accepts, so the request waits for an answer until the check is cancelled, as when
        // the AppHost stops during a check.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var healthCheck = new KustainerHealthCheck(
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"));

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(1));

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cts.Token);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("The health check was cancelled.", result.Description);
        Assert.Null(result.Exception);
    }

    [Fact]
    public async Task HealthCheckIsUnhealthyWithoutExceptionWhileTheAppHostIsStopping()
    {
        // Arrange: nothing listens on the port, as when the emulator has been stopped before the AppHost.
        int port;

        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        using var applicationStopping = new CancellationTokenSource();
        await applicationStopping.CancelAsync();

        var healthCheck = new KustainerHealthCheck(
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"),
            database: null,
            applicationStopping.Token);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("The AppHost is stopping.", result.Description);
        Assert.Null(result.Exception);
    }

    [Fact]
    public async Task HealthCheckIsUnhealthyWithoutExceptionWhileTheEmulatorCannotBeReached()
    {
        // Arrange: nothing listens on the port, as while the emulator's container is starting.
        int port;

        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        var healthCheck = new KustainerHealthCheck(
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"));

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert: the reason is kept in the description, without the exception and its stack trace.
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.StartsWith("The emulator can't be reached yet: ", result.Description, StringComparison.Ordinal);
        Assert.Null(result.Exception);
    }

    [Fact]
    public async Task HealthCheckIsUnhealthyWithoutExceptionWhileTheEmulatorDropsTheConnection()
    {
        // Arrange: the port accepts connections and closes them, as Docker's port proxy does before the emulator listens.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        var dropping = AcceptAndCloseAsync(listener, cts.Token);

        var healthCheck = new KustainerHealthCheck(
            KustoHostingExtensions.CreateConnectionStringBuilder($"http://localhost:{port}"));

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cts.Token);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.StartsWith("The emulator can't be reached yet: ", result.Description, StringComparison.Ordinal);
        Assert.Null(result.Exception);

        await cts.CancelAsync();
        await dropping;
    }

    /// <summary>
    /// Accepts every connection and closes it without an answer, until cancelled.
    /// </summary>
    private static async Task AcceptAndCloseAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                client.Client.Close();
            }
        }
        catch (OperationCanceledException)
        {
            // The test is done.
        }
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

    [Fact]
    public async Task DatabaseHealthCheckIsUnhealthyWhileTheDatabaseIsBeingCreated()
    {
        // Arrange: a fake emulator that answers every query, but the database's creation (and its creation script) has
        // not run, because the emulator never turned ready.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        var serving = ServeQueriesAsync(listener, cts.Token);

        var appBuilder = DistributedApplication.CreateBuilder();
        var database = appBuilder
            .AddKustainer()
            .WithEndpoint("http", e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", port))
            .AddDatabase("db");

        await using var app = appBuilder.Build();
        await appBuilder.Eventing.PublishAsync(new ConnectionStringAvailableEvent(database.Resource, app.Services), cts.Token);

        var healthCheckKey = database.Resource.Annotations.OfType<HealthCheckAnnotation>().Single().Key;

        // Act
        var report = await app.Services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == healthCheckKey, cts.Token);

        // Assert
        var entry = Assert.Single(report.Entries).Value;
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal("The database is being created.", entry.Description);
        Assert.Null(entry.Exception);

        await cts.CancelAsync();
        await serving;
    }

    /// <summary>
    /// Answers every request with the emulator's response to <c>print message = "Hello, World!"</c>.
    /// </summary>
    private static async Task ServeQueriesAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        const string queryResult =
            """{"Tables":[{"TableName":"Table_0","Columns":[{"ColumnName":"message","DataType":"String","ColumnType":"string"}],"Rows":[["Hello, World!"]]}]}""";

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                var stream = client.GetStream();
                await ReadRequestAsync(stream, cancellationToken);

                var bytes = Encoding.UTF8.GetBytes(queryResult);
                var head = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken);
                await stream.WriteAsync(bytes, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The test is done.
        }
    }

    /// <summary>
    /// Answers every request until cancelled: a <c>.show version</c> result for control commands, and the emulator's
    /// "database not found" error for queries.
    /// </summary>
    private static async Task ServeEmulatorWithoutDefaultDatabaseAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        const string versionResult =
            """{"Tables":[{"TableName":"Table_0","Columns":[{"ColumnName":"BuildVersion","DataType":"String","ColumnType":"string"}],"Rows":[["1.0"]]}]}""";
        const string databaseNotFound =
            """{"error":{"code":"BadRequest_EntityNotFound","message":"Request is invalid and cannot be executed.","@type":"Kusto.Data.Exceptions.EntityNotFoundException","@message":"Entity ID 'NetDefaultDB' of kind 'Database' was not found.","@failureCode":400}}""";

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, cancellationToken);

                var (status, body) = request.StartsWith("POST /v1/rest/mgmt", StringComparison.Ordinal)
                    ? ("200 OK", versionResult)
                    : ("400 Bad Request", databaseNotFound);

                var bytes = Encoding.UTF8.GetBytes(body);
                var head = $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken);
                await stream.WriteAsync(bytes, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The test is done.
        }
    }

    /// <summary>
    /// Reads an HTTP request's headers and, by its Content-Length, its body, so that closing the connection doesn't
    /// reset it before the client has read the response.
    /// </summary>
    private static async Task<string> ReadRequestAsync(
        NetworkStream stream,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        var received = new List<byte>();
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                return Encoding.ASCII.GetString(received.ToArray());
            }

            received.AddRange(buffer.AsSpan(0, read));
            headerEnd = Encoding.ASCII.GetString(received.ToArray()).IndexOf("\r\n\r\n", StringComparison.Ordinal);
        }

        var headers = Encoding.ASCII.GetString(received.ToArray(), 0, headerEnd);
        var contentLength = headers
            .Split("\r\n")
            .Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            .Select(line => int.Parse(line["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture))
            .FirstOrDefault();

        var remaining = contentLength - (received.Count - headerEnd - 4);
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, System.Math.Min(buffer.Length, remaining)), cancellationToken);
            if (read == 0)
            {
                break;
            }

            remaining -= read;
        }

        return headers;
    }
}