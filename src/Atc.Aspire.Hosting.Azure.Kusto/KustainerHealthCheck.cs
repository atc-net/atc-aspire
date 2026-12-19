namespace Atc.Aspire.Hosting.Azure.Kusto;

/// <summary>
/// A health check that the Kustainer (Kusto emulator) answers queries: against its default database (<c>NetDefaultDB</c>)
/// for the emulator, and against the database for a database resource.
/// </summary>
/// <remarks>
/// The emulator answers control commands such as <c>.show version</c> before its default database can serve queries, so
/// the emulator is only healthy once a query succeeds. A database is only healthy once it has been created and its
/// creation script has completed; when either failed, it stays unhealthy.
/// </remarks>
internal sealed class KustainerHealthCheck : IHealthCheck
{
    private readonly KustoConnectionStringBuilder? kcsb;
    private readonly KustoDatabaseResource? database;
    private readonly CancellationToken applicationStopping;

    private static readonly ClientRequestProperties DefaultClientRequestProperties = GetClientRequestProperties();

    /// <summary>
    /// Initializes a new instance of the <see cref="KustainerHealthCheck"/> class.
    /// </summary>
    /// <param name="connectionStringBuilder">
    /// The connection string builder, or <see langword="null"/> while the connection string is not available.
    /// </param>
    /// <param name="database">The database to check, or <see langword="null"/> to check the emulator.</param>
    /// <param name="applicationStopping">Cancelled when the AppHost starts to stop.</param>
    public KustainerHealthCheck(
        KustoConnectionStringBuilder? connectionStringBuilder,
        KustoDatabaseResource? database = null,
        CancellationToken applicationStopping = default)
    {
        this.kcsb = connectionStringBuilder;
        this.database = database;
        this.applicationStopping = applicationStopping;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (database is not null)
        {
            var status = database.CreationStatus;

            if (status.FailureMessage is not null)
            {
                // No exception here: CreateDatabaseAsync logged it when the creation failed, and the health check
                // service would log it again, with its stack trace, on every check.
                return HealthCheckResult.Unhealthy($"Creating the database failed: {status.FailureMessage}");
            }

            if (!status.IsReady)
            {
                return HealthCheckResult.Unhealthy("The database is being created.");
            }
        }

        if (kcsb is null)
        {
            return HealthCheckResult.Unhealthy("The connection string is not available yet.");
        }

        // The health check service logs every unhealthy result as an error, with its exception. The expected failures
        // below are reported without the exception, so they don't fill the log with stack traces.
        try
        {
            return await CheckDatabaseHealthAsync(kcsb, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (applicationStopping.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("The AppHost is stopping.");
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("The health check was cancelled.");
        }
        catch (EntityNotFoundException)
        {
            // The emulator answers before its default database can be queried, and a database is created after it.
            return HealthCheckResult.Unhealthy($"The database '{kcsb.InitialCatalog}' can't be queried yet.");
        }
        catch (KustoClientException ex) when (!ex.IsPermanent)
        {
            // The request didn't reach the emulator, e.g. while its container is starting: the connection is refused, or
            // accepted and dropped. Other client errors, e.g. an invalid connection string, are reported with the exception.
            return HealthCheckResult.Unhealthy($"The emulator can't be reached yet: {ex.Message}");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(exception: ex);
        }
    }

    private static ClientRequestProperties GetClientRequestProperties()
    {
        var clientRequestProps = new ClientRequestProperties();
        clientRequestProps.SetOption("client_timeout", TimeSpan.FromSeconds(30));
        return clientRequestProps;
    }

    private static async Task<HealthCheckResult> CheckDatabaseHealthAsync(
        KustoConnectionStringBuilder connectionStringBuilder,
        CancellationToken cancellationToken)
    {
        const string query = "print message = \"Hello, World!\"";

        using var client = KustoClientFactory.CreateCslQueryProvider(connectionStringBuilder);
        using var reader = await client.ExecuteQueryAsync(client.DefaultDatabaseName, query, DefaultClientRequestProperties, cancellationToken).ConfigureAwait(false);
        return reader.Read()
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}