namespace Atc.Aspire.Hosting;

/// <summary>
/// A target an external service can point to, e.g. a local instance or a shared environment,
/// offered as a choice when the AppHost asks for the external service's URL.
/// </summary>
/// <param name="Name">The name shown in the choice, e.g. <c>LOCAL</c> or <c>DEV</c>.</param>
/// <param name="Url">The absolute HTTP or HTTPS URL of the external service in this target, e.g. <c>https://localhost:5001</c>.</param>
/// <remarks>
/// The URL is validated when the target is added to an external service, the same way on every operating system.
/// </remarks>
public sealed record ExternalServiceTarget(string Name, Uri Url)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalServiceTarget"/> class.
    /// </summary>
    /// <param name="name">The name shown in the choice, e.g. <c>LOCAL</c> or <c>DEV</c>.</param>
    /// <param name="url">The absolute HTTP or HTTPS URL of the external service in this target, e.g. <c>https://localhost:5001</c>.</param>
    public ExternalServiceTarget(
        string name,
        string url)
        : this(name, new Uri(url, UriKind.RelativeOrAbsolute))
    {
    }
}