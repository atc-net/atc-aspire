namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// How far the creation of a <see cref="KustoDatabaseResource"/>, including its creation script, has come. The database's
/// health check reports it until the database is ready.
/// </summary>
internal sealed class KustoDatabaseCreationStatus
{
    private KustoDatabaseCreationStatus(
        bool isReady,
        string? failureMessage)
    {
        IsReady = isReady;
        FailureMessage = failureMessage;
    }

    /// <summary>
    /// Gets the status of a database that is not created yet, or whose creation script is still running.
    /// </summary>
    public static KustoDatabaseCreationStatus Creating { get; } = new(isReady: false, failureMessage: null);

    /// <summary>
    /// Gets the status of a database that was created or attached, and whose creation script has completed.
    /// </summary>
    public static KustoDatabaseCreationStatus Ready { get; } = new(isReady: true, failureMessage: null);

    /// <summary>
    /// Creates the status of a database whose creation or creation script failed.
    /// </summary>
    /// <param name="message">The reason it failed.</param>
    /// <returns>The status.</returns>
    public static KustoDatabaseCreationStatus Failed(string message)
        => new(isReady: false, failureMessage: message);

    /// <summary>
    /// Gets a value indicating whether the database can be used.
    /// </summary>
    public bool IsReady { get; }

    /// <summary>
    /// Gets the reason the database or its creation script failed, or <see langword="null"/> when nothing failed.
    /// </summary>
    public string? FailureMessage { get; }
}