namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Extension methods for registering Kustainer (Kusto emulator) health checks.
/// </summary>
internal static class KustainerHealthCheckBuilderExtensions
{
    /// <summary>
    /// Adds a Kustainer health check to the <see cref="IHealthChecksBuilder"/>.
    /// </summary>
    /// <param name="builder">The health checks builder.</param>
    /// <param name="name">The name of the health check.</param>
    /// <param name="kcsbFactory">
    /// A factory that provides the connection string builder used by the health check, or <see langword="null"/> while the
    /// connection string is not available.
    /// </param>
    /// <param name="database">The database to check, or <see langword="null"/> to check the emulator.</param>
    /// <returns>The <see cref="IHealthChecksBuilder"/>.</returns>
    public static IHealthChecksBuilder AddKustoHealthCheck(
        this IHealthChecksBuilder builder,
        string name,
        Func<IServiceProvider, KustoConnectionStringBuilder?> kcsbFactory,
        KustoDatabaseResource? database = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(kcsbFactory);

        return builder.Add(new HealthCheckRegistration(
            name,
            sp => new KustainerHealthCheck(
                kcsbFactory(sp),
                database,
                sp.GetService<IHostApplicationLifetime>()?.ApplicationStopping ?? CancellationToken.None),
            failureStatus: null,
            tags: null,
            timeout: null));
    }
}