namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

public sealed class KustainerDatabaseCreationTests
{
    private const string EmptyResult =
        """{"Tables":[{"TableName":"Table_0","Columns":[{"ColumnName":"DatabaseName","DataType":"String","ColumnType":"string"},{"ColumnName":"Name","DataType":"String","ColumnType":"string"}],"Rows":[]}]}""";

    private const string ServiceBusy =
        """{"error":{"code":"ServiceUnavailable","message":"The service is busy.","@type":"Kusto.Data.Exceptions.KustoServiceException","@message":"The service is busy.","@failureCode":503,"@permanent":false}}""";

    private const string AttachFailed =
        """{"error":{"code":"BadRequest","message":"Request is invalid and cannot be executed.","@type":"Kusto.Data.Exceptions.KustoBadRequestException","@message":"Metadata of database 'db' on the persistent storage is corrupt.","@failureCode":400,"@permanent":true}}""";

    [Fact]
    public async Task DatabaseFailsToStartWhenTheDataVolumeCannotBeAttached()
    {
        // Arrange: a fake emulator whose data volume holds a database it can't attach, e.g. a partly written one; it
        // would create a new, empty database if asked.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        var serving = ServeAsync(
            listener,
            request => request.Contains(".attach database", StringComparison.Ordinal)
                ? ("400 Bad Request", AttachFailed)
                : ("200 OK", EmptyResult),
            cts.Token);

        var appBuilder = DistributedApplication.CreateBuilder();
        var kusto = appBuilder
            .AddKustainer()
            .WithEndpoint("http", e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", port))
            .WithDataVolume("volume");
        var database = kusto.AddDatabase("db");

        await using var app = appBuilder.Build();
        await appBuilder.Eventing.PublishAsync(new ConnectionStringAvailableEvent(kusto.Resource, app.Services), cts.Token);

        // Act: the emulator turns ready, so its databases are set up
        await appBuilder.Eventing.PublishAsync(new ResourceReadyEvent(kusto.Resource, app.Services), cts.Token);

        var failure = await Record.ExceptionAsync(() => app.Services
            .GetRequiredService<ResourceNotificationService>()
            .WaitForResourceAsync(database.Resource.Name, KnownResourceStates.FailedToStart, cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(10), cts.Token));

        // Assert: the database failed to start instead of being created empty next to the data that is still on the
        // volume.
        Assert.Null(failure);

        await cts.CancelAsync();
        await serving;
    }

    [Fact]
    public async Task DatabaseIsNotReportedFailedWhenTheAppHostStopsDuringCreation()
    {
        // Arrange: a fake emulator that stays busy, so the database creation keeps retrying until the AppHost stops.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var serverCts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        serverCts.CancelAfter(TimeSpan.FromSeconds(60));
        var serving = ServeAsync(listener, _ => ("503 Service Unavailable", ServiceBusy), serverCts.Token);

        var appBuilder = DistributedApplication.CreateBuilder();
        var kusto = appBuilder
            .AddKustainer()
            .WithEndpoint("http", e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", port));
        var database = kusto.AddDatabase("db");

        await using var app = appBuilder.Build();
        await appBuilder.Eventing.PublishAsync(new ConnectionStringAvailableEvent(kusto.Resource, app.Services), serverCts.Token);
        await appBuilder.Eventing.PublishAsync(new ConnectionStringAvailableEvent(database.Resource, app.Services), serverCts.Token);

        var healthCheckKey = database.Resource.Annotations.OfType<HealthCheckAnnotation>().Single().Key;

        using var appHostStopping = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        // Act: the emulator turns ready, and the AppHost stops while the database is being created
        await appBuilder.Eventing.PublishAsync(new ResourceReadyEvent(kusto.Resource, app.Services), appHostStopping.Token);

        var report = await app.Services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == healthCheckKey, serverCts.Token);

        // Assert: the database is still reported as being created, not as failed
        var entry = Assert.Single(report.Entries).Value;
        Assert.Equal("The database is being created.", entry.Description);

        await serverCts.CancelAsync();
        await serving;
    }

    /// <summary>
    /// Answers every request with the status and body <paramref name="respond"/> returns for it.
    /// </summary>
    private static async Task ServeAsync(
        TcpListener listener,
        Func<string, (string Status, string Body)> respond,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(cancellationToken);
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, cancellationToken);

                var (status, body) = respond(request);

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
    /// Reads one HTTP request and returns it, with its body.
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
                return Encoding.UTF8.GetString(received.ToArray());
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

        while (received.Count - headerEnd - 4 < contentLength)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);

            if (read == 0)
            {
                break;
            }

            received.AddRange(buffer.AsSpan(0, read));
        }

        return Encoding.UTF8.GetString(received.ToArray());
    }
}