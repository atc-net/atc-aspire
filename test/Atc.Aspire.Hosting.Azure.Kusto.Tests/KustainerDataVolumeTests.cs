namespace Atc.Aspire.Hosting.Azure.Kusto.Tests;

[Trait(Traits.Category, Traits.Categories.Integration)]
public sealed class KustainerDataVolumeTests
{
    private const string DatabaseName = "volumedb";

    private const string CreationScript =
        """
        .execute database script with (ThrowOnErrors = true) <|
        .create-merge table T (a: string)
        .ingest inline into table T <|
        hello
        """;

    private const string ScriptCompleted = "Completed custom creation script";

    private const string DatabaseAttached = "Attached existing database";

    private const string ScriptSkipped = "Skipped the custom creation script";

    private const string ScriptChanged = "it has changed since it completed";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper output;

    public KustainerDataVolumeTests(ITestOutputHelper output)
        => this.output = output;

    [Fact]
    public async Task DataVolumeKeepsTheDatabaseAndRunsTheCreationScriptOnce()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var volumeName = $"atc-kusto-test-{Guid.NewGuid():N}";

        try
        {
            // Act: run the AppHost twice with the same volume; every run gets a new container
            var firstRun = await RunAndCountRowsAsync(volumeName, cancellationToken);
            var secondRun = await RunAndCountRowsAsync(volumeName, cancellationToken);

            // Assert: the first run created the database and ran the script; the second attached the database from the
            // volume, with its row, and didn't run the script again
            Assert.Contains(ScriptCompleted, firstRun.Outcome, StringComparison.Ordinal);
            Assert.Equal(1, firstRun.Count);
            Assert.Contains(DatabaseAttached, secondRun.Outcome, StringComparison.Ordinal);
            Assert.Equal(1, secondRun.Count);
        }
        finally
        {
            await RemoveVolumeAsync(volumeName);
        }
    }

    [Fact]
    public async Task DataVolumeRunsTheCreationScriptAgainAfterItFailed()
    {
        // Arrange: the first run's second command refers to a table that doesn't exist; the second run has it fixed
        var cancellationToken = TestContext.Current.CancellationToken;
        var volumeName = $"atc-kusto-test-{Guid.NewGuid():N}";

        try
        {
            // Act: run the AppHost twice with the same volume; every run gets a new container
            var firstRun = await RunUntilHealthyOrFailedAsync(volumeName, ".create-or-alter function F() { UnknownTable }", cancellationToken);
            var secondRun = await RunUntilHealthyOrFailedAsync(volumeName, ".create-or-alter function F() { T }", cancellationToken);

            // Assert: the first run's database failed; the second run attached it, ran the fixed script and its function
            // reads the table
            Assert.Equal("Failed", firstRun);
            Assert.Equal("Healthy, F() returned 0 rows", secondRun);
        }
        finally
        {
            await RemoveVolumeAsync(volumeName);
        }
    }

    [Fact]
    public async Task DataVolumeWarnsWhenTheCreationScriptHasChanged()
    {
        // Arrange: the second run's creation script differs from the one that completed in the first run
        var cancellationToken = TestContext.Current.CancellationToken;
        var volumeName = $"atc-kusto-test-{Guid.NewGuid():N}";

        try
        {
            // Act: run the AppHost twice with the same volume; every run gets a new container
            var firstRun = await RunUntilCreationScriptOutcomeAsync(volumeName, ".create-merge table T (a: string)", cancellationToken);
            var secondRun = await RunUntilCreationScriptOutcomeAsync(volumeName, ".create-merge table T (a: string, b: string)", cancellationToken);

            // Assert: the first run ran the script; the second skipped the changed script and said so
            Assert.Contains(ScriptCompleted, firstRun, StringComparison.Ordinal);
            Assert.Contains(ScriptChanged, secondRun, StringComparison.Ordinal);
        }
        finally
        {
            await RemoveVolumeAsync(volumeName);
        }
    }

    /// <summary>
    /// Runs the AppHost once with a database whose creation script is <paramref name="script"/>, and returns the
    /// database's log line that says whether the script ran or was skipped.
    /// </summary>
    private async Task<string> RunUntilCreationScriptOutcomeAsync(
        string volumeName,
        string script,
        CancellationToken cancellationToken)
    {
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .WithDataVolume(volumeName)
            .AddDatabase("changeddb")
            .WithCreationScript(script);

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        string? outcome = null;
        await app.WaitForTextAsync(
                line =>
                {
                    if (!line.Contains(ScriptCompleted, StringComparison.Ordinal) &&
                        !line.Contains(ScriptSkipped, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    outcome = line;
                    return true;
                },
                database.Resource.Name,
                cancellationToken)
            .WaitAsync(StartTimeout, cancellationToken);

        return outcome!;
    }

    /// <summary>
    /// Runs the AppHost once with a database whose creation script creates table T and then runs
    /// <paramref name="functionCommand"/>, and returns whether the database failed, or turned healthy and what F() returned.
    /// </summary>
    private async Task<string> RunUntilHealthyOrFailedAsync(
        string volumeName,
        string functionCommand,
        CancellationToken cancellationToken)
    {
        const string retryDatabaseName = "retrydb";

        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .WithDataVolume(volumeName)
            .AddDatabase(retryDatabaseName)
            .WithCreationScript(
                $"""
                 .execute database script with (ThrowOnErrors = true) <|
                 .create-merge table T (a: string)

                 {functionCommand}
                 """);

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        try
        {
            await app.ResourceNotifications
                .WaitForResourceHealthyAsync(database.Resource.Name, WaitBehavior.StopOnResourceUnavailable, cancellationToken)
                .WaitAsync(StartTimeout, cancellationToken);
        }
        catch (DistributedApplicationException)
        {
            return "Failed";
        }

        var connectionString = await database.Resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
        using var client = KustoClientFactory.CreateCslQueryProvider(new KustoConnectionStringBuilder(connectionString));
        using var reader = await client.ExecuteQueryAsync(retryDatabaseName, "F() | count", new ClientRequestProperties(), cancellationToken);

        return reader.Read()
            ? $"Healthy, F() returned {reader.GetInt64(0)} rows"
            : "Healthy, F() returned nothing";
    }

    /// <summary>
    /// Runs the AppHost once and returns the database's log line that says how it was set up, and the rows in T.
    /// </summary>
    private async Task<(string Outcome, long Count)> RunAndCountRowsAsync(
        string volumeName,
        CancellationToken cancellationToken)
    {
        await using var builder = TestDistributedApplicationBuilder.Create<Projects.Atc_Aspire_Hosting_Azure_Kusto_AppHost>(output);
        var database = builder
            .AddKustainer()
            .WithDataVolume(volumeName)
            .AddDatabase(DatabaseName)
            .WithCreationScript(CreationScript);

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        string? outcome = null;
        await app.WaitForTextAsync(
                line =>
                {
                    if (!line.Contains(ScriptCompleted, StringComparison.Ordinal) &&
                        !line.Contains(DatabaseAttached, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    outcome = line;
                    return true;
                },
                database.Resource.Name,
                cancellationToken)
            .WaitAsync(StartTimeout, cancellationToken);

        var connectionString = await database.Resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
        using var client = KustoClientFactory.CreateCslQueryProvider(new KustoConnectionStringBuilder(connectionString));
        using var reader = await client.ExecuteQueryAsync(DatabaseName, "T | count", new ClientRequestProperties(), cancellationToken);

        if (!reader.Read())
        {
            throw new InvalidOperationException("T | count returned no rows.");
        }

        return (outcome!, reader.GetInt64(0));
    }

    private async Task RemoveVolumeAsync(string volumeName)
    {
        // The container may still be removed in the background, so retry while the volume is in use
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var process = Process.Start(new ProcessStartInfo("docker", $"volume rm {volumeName}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (process is null)
            {
                return;
            }

            await process.WaitForExitAsync();

            if (process.ExitCode == 0)
            {
                return;
            }

            output.WriteLine($"docker volume rm {volumeName}: {await process.StandardError.ReadToEndAsync()}");
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}