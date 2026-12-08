// ReSharper disable once CheckNamespace
namespace Aspire.Hosting;

/// <summary>
/// Extension methods for adding external services whose target is chosen when the AppHost starts,
/// and for referencing external services from resources.
/// </summary>
public static class ExternalServiceTargetBuilderExtensions
{
    /// <summary>
    /// The resource type of the URL parameter, which together with <see cref="CustomResourceSnapshot.IsHidden"/>
    /// keeps the parameter out of the dashboard's resource list.
    /// </summary>
    private const string HiddenParameterResourceType = "CustomHiddenParameterType";

    /// <summary>
    /// The path of the external service's HTTP health check.
    /// </summary>
    private const string HealthCheckPath = "/health";

    /// <summary>
    /// Adds an external service whose URL is a parameter, which the AppHost asks for as a choice between
    /// the given <paramref name="targets"/>, e.g. a local instance and a shared environment.
    /// The chosen URL is kept like any other parameter value, e.g. in the AppHost's user secrets,
    /// so it is only asked for again when the value is removed.
    /// </summary>
    /// <remarks>
    /// The parameter is hidden on the dashboard, and the external service gets an HTTP health check on <c>/health</c>.
    /// Reference the external service from a resource with
    /// <see cref="WithExternalServiceReference{T}(IResourceBuilder{T}, IResourceBuilder{ExternalServiceResource}, string, bool)"/>.
    /// </remarks>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The name of the external service resource, e.g. <c>catalog</c>.</param>
    /// <param name="parameterName">
    /// The name of the URL parameter, e.g. <c>catalog-api-target-url</c>.
    /// Its value is stored under <c>Parameters:{parameterName}</c>, so keep the name stable to keep stored choices.
    /// </param>
    /// <param name="displayName">
    /// The service's name in the prompt, e.g. <c>Catalog API</c>, which is shown as "Catalog API Target Environment".
    /// </param>
    /// <param name="targets">The targets to choose between, in the order they are offered.</param>
    /// <returns>The external service resource builder.</returns>
    public static IResourceBuilder<ExternalServiceResource> AddExternalServiceWithTargets(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        [ResourceName] string parameterName,
        string displayName,
        params ExternalServiceTarget[] targets)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterName);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ValidateTargets(targets);

        var options = targets
            .Select(target => KeyValuePair.Create(target.Url.OriginalString, target.Name))
            .ToList();

        var url = builder
            .AddParameter(parameterName)
            .WithDescription($"The URL of {displayName}")
#pragma warning disable ASPIREINTERACTION001
            .WithCustomInput(parameter => new InteractionInput
            {
                Name = parameter.Name,
                InputType = InputType.Choice,
                Label = $"{displayName} Target Environment",
                Options = options,
            })
#pragma warning restore ASPIREINTERACTION001
            .WithInitialState(new CustomResourceSnapshot
            {
                ResourceType = HiddenParameterResourceType,
                Properties = [],
                IsHidden = true,
            });

        return builder
            .AddExternalService(name, url)
            .WithHttpHealthCheck(HealthCheckPath);
    }

    /// <summary>
    /// References an external service from a resource: it adds the service discovery reference,
    /// sets the <c>{serviceClientSectionName}__BaseAddress</c> environment variable to the external service's URL,
    /// and by default shows the external service as a child of the resource on the dashboard.
    /// </summary>
    /// <remarks>
    /// The resource doesn't wait for the external service, so a stopped or unhealthy external service doesn't block startup.
    /// </remarks>
    /// <typeparam name="T">The type of the resource.</typeparam>
    /// <param name="builder">The builder of the resource that uses the external service.</param>
    /// <param name="externalService">The external service.</param>
    /// <param name="serviceClientSectionName">
    /// The configuration section of the resource's client for the external service, e.g. <c>CatalogServiceClient</c>,
    /// which sets <c>CatalogServiceClient__BaseAddress</c>.
    /// </param>
    /// <param name="showAsChild">
    /// Whether to show the external service as a child of the resource on the dashboard.
    /// A resource is shown under one parent only, so pass <see langword="false"/> for all but one of the resources
    /// that reference the same external service.
    /// </param>
    /// <returns>The resource builder.</returns>
    public static IResourceBuilder<T> WithExternalServiceReference<T>(
        this IResourceBuilder<T> builder,
        IResourceBuilder<ExternalServiceResource> externalService,
        string serviceClientSectionName,
        bool showAsChild = true)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(externalService);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceClientSectionName);

        var variableName = $"{serviceClientSectionName}__BaseAddress";

        builder.WithReference(externalService);

        if (externalService.Resource.UrlParameter is { } urlParameter)
        {
            builder.WithEnvironment(variableName, builder.ApplicationBuilder.CreateResourceBuilder(urlParameter));
        }
        else
        {
            builder.WithEnvironment(variableName, externalService.Resource.Uri!.ToString());
        }

        if (showAsChild)
        {
            builder.WithChildRelationship(externalService);
        }

        return builder;
    }

    private static void ValidateTargets(ExternalServiceTarget[] targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (targets.Length == 0)
        {
            throw new ArgumentException("At least one target is required.", nameof(targets));
        }

        if (!targets.All(IsValidTarget))
        {
            throw new ArgumentException(
                "Each target needs a name and an absolute HTTP or HTTPS URL.",
                nameof(targets));
        }
    }

    /// <summary>
    /// Gets whether a target has a name and an absolute HTTP or HTTPS URL.
    /// </summary>
    /// <param name="target">The target, which is <see langword="null"/> when a caller ignores the nullable annotations.</param>
    /// <returns><see langword="true"/> if the target is valid; otherwise, <see langword="false"/>.</returns>
    private static bool IsValidTarget(ExternalServiceTarget? target)
        => target is not null &&
           !string.IsNullOrWhiteSpace(target.Name) &&
           IsHttpUrl(target.Url);

    /// <summary>
    /// Gets whether a URL is an absolute HTTP or HTTPS URL. Checking the scheme matters on Linux and macOS,
    /// where a path like <c>/catalog</c> is an absolute file URL.
    /// </summary>
    /// <param name="url">The URL.</param>
    /// <returns><see langword="true"/> if the URL is an absolute HTTP or HTTPS URL; otherwise, <see langword="false"/>.</returns>
    private static bool IsHttpUrl(Uri? url)
        => url is { IsAbsoluteUri: true } &&
           (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}