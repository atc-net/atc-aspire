// ReSharper disable once CheckNamespace
namespace Aspire.Hosting;

/// <summary>
/// Extension methods for referencing resources that are waited for.
/// </summary>
public static class ReferenceAndWaitForBuilderExtensions
{
    /// <summary>
    /// Injects a connection string as an environment variable from the source resource into the destination resource,
    /// using the source resource's name as the connection string name (if not overridden).
    /// The format of the environment variable will be "ConnectionStrings__{sourceResourceName}={connectionString}".
    /// Each resource defines the format of the connection string value.
    /// Additionally, this method will ensure that the resource waits until the referenced resource is started or healthy
    /// (depending on the resource) before starting itself.
    /// </summary>
    /// <typeparam name="TDestination">The destination resource.</typeparam>
    /// <param name="builder">The resource where connection string will be injected.</param>
    /// <param name="source">The resource from which to extract the connection string.</param>
    /// <param name="connectionName">
    /// An override of the source resource's name for the connection string.
    /// The resulting connection string will be "ConnectionStrings__connectionName" if this is not null.
    /// </param>
    /// <returns>The <see cref="IResourceBuilder{T}"/>.</returns>
    public static IResourceBuilder<TDestination> WithReferenceAndWaitFor<TDestination>(
        this IResourceBuilder<TDestination> builder,
        IResourceBuilder<IResourceWithConnectionString> source,
        string? connectionName = null)
        where TDestination : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(source);

        builder.WithReference(source, connectionName);
        builder.WaitFor(source);
        return builder;
    }
}