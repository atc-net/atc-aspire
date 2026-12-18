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

    private static readonly ClientRequestProperties DefaultClientRequestProperties = GetClientRequestProperties();

    /// <summary>
    /// Initializes a new instance of the <see cref="KustainerHealthCheck"/> class.
    /// </summary>
    /// <param name="connectionStringBuilder">
    /// The connection string builder, or <see langword="null"/> while the connection string is not available.
    /// </param>
    /// <param name="database">The database to check, or <see langword="null"/> to check the emulator.</param>
    public KustainerHealthCheck(
        KustoConnectionStringBuilder? connectionStringBuilder,
        KustoDatabaseResource? database = null)
    {
        this.kcsb = connectionStringBuilder;
        this.database = database;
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

        try
        {
            return await CheckDatabaseHealthAsync(kcsb, cancellationToken).ConfigureAwait(false);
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