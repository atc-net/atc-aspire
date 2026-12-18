namespace Atc.Aspire.Hosting.Azure.Kusto;

/// <summary>
/// A health check that the Kustainer (Kusto emulator) answers queries: against its default database (<c>NetDefaultDB</c>)
/// for the emulator, and against the database for a database resource.
/// </summary>
/// <remarks>
/// The emulator answers control commands such as <c>.show version</c> before its default database can serve queries, so
/// the emulator is only healthy once a query succeeds.
/// </remarks>
internal sealed class KustainerHealthCheck : IHealthCheck
{
    private readonly KustoConnectionStringBuilder kcsb;

    private static readonly ClientRequestProperties DefaultClientRequestProperties = GetClientRequestProperties();

    public KustainerHealthCheck(
        KustoConnectionStringBuilder connectionStringBuilder)
    {
        ArgumentNullException.ThrowIfNull(connectionStringBuilder);

        this.kcsb = connectionStringBuilder;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await CheckDatabaseHealthAsync(cancellationToken).ConfigureAwait(false);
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

    private async Task<HealthCheckResult> CheckDatabaseHealthAsync(
        CancellationToken cancellationToken)
    {
        const string query = "print message = \"Hello, World!\"";

        using var client = KustoClientFactory.CreateCslQueryProvider(kcsb);
        using var reader = await client.ExecuteQueryAsync(client.DefaultDatabaseName, query, DefaultClientRequestProperties, cancellationToken).ConfigureAwait(false);
        return reader.Read()
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}