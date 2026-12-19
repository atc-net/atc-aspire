namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public sealed class KustainerCreationScriptTests
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper output;

    public KustainerCreationScriptTests(ITestOutputHelper output)
        => this.output = output;

    [Fact]
    public async Task DatabaseWithCreationScriptsIsHealthyOnceEveryCommandHasRun()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .AddDatabase("scriptsdb")
            .WithCreationScripts(
                ".create-merge table T (a: string)",
                ".create-or-alter function F() { T }");

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        // Act
        await app.ResourceNotifications
            .WaitForResourceHealthyAsync(database.Resource.Name, WaitBehavior.StopOnResourceUnavailable, cancellationToken)
            .WaitAsync(StartTimeout, cancellationToken);

        var connectionString = await database.Resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
        using var client = KustoClientFactory.CreateCslQueryProvider(new KustoConnectionStringBuilder(connectionString));
        using var reader = await client.ExecuteQueryAsync("scriptsdb", "F() | count", new ClientRequestProperties(), cancellationToken);
        var rowFound = reader.Read();

        // Assert: the function exists and reads the table, so both commands have run.
        Assert.True(rowFound);
        Assert.Equal(0, reader.GetInt64(0));
    }

    [Fact]
    public async Task DatabaseWithCreationScriptsFailsWhenOneCommandFails()
    {
        // Arrange: the second command refers to a table that doesn't exist.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .AddDatabase("failscriptsdb")
            .WithCreationScripts(
                ".create-merge table T (a: string)",
                ".create-or-alter function F() { UnknownTable }");

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        // Act
        var exception = await Record.ExceptionAsync(async () =>
        {
            await app.ResourceNotifications
                .WaitForResourceHealthyAsync(database.Resource.Name, WaitBehavior.StopOnResourceUnavailable, cancellationToken)
                .WaitAsync(StartTimeout, cancellationToken);
        });

        // Assert: the wait stops because the database failed to start, instead of passing or timing out.
        Assert.IsType<DistributedApplicationException>(exception);
    }

    [Fact]
    public async Task DatabaseWithFailingCreationScriptIsUnhealthy()
    {
        // Arrange: the function refers to a table that doesn't exist, so the creation script fails after the database
        // itself was created.
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .AddDatabase("faildb")
            .WithCreationScript(".create-or-alter function F() { UnknownTable }");

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        await app.ResourceNotifications
            .WaitForResourceAsync(database.Resource.Name, KnownResourceStates.FailedToStart, cancellationToken)
            .WaitAsync(StartTimeout, cancellationToken);

        var healthCheckKey = database.Resource.Annotations.OfType<HealthCheckAnnotation>().Single().Key;

        // Act
        var report = await app.Services
            .GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == healthCheckKey, cancellationToken);

        // Assert
        var entry = Assert.Single(report.Entries).Value;
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.StartsWith("Creating the database failed: ", entry.Description, StringComparison.Ordinal);
        Assert.Null(entry.Exception);
    }
}