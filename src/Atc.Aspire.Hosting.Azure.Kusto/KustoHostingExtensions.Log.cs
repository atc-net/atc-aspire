// ReSharper disable once CheckNamespace
namespace Aspire.Hosting;

public static partial class KustoHostingExtensions
{
    [LoggerMessage(
        EventId = 100,
        Level = LogLevel.Debug,
        Message = "Creating database '{DatabaseName}'")]
    private static partial void LogCreatingDatabase(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 101,
        Level = LogLevel.Debug,
        Message = "Database '{DatabaseName}' created successfully")]
    private static partial void LogDatabaseCreated(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 102,
        Level = LogLevel.Information,
        Message = "Executing custom creation script for database '{DatabaseName}'")]
    private static partial void LogExecutingCreationScript(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 103,
        Level = LogLevel.Information,
        Message = "Completed custom creation script for database '{DatabaseName}'")]
    private static partial void LogCompletedCreationScript(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 104,
        Level = LogLevel.Information,
        Message = "Attached existing database '{DatabaseName}' from the data volume")]
    private static partial void LogAttachedDatabase(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 105,
        Level = LogLevel.Debug,
        Message = "No database '{DatabaseName}' to attach from the data volume: {Reason}")]
    private static partial void LogNoDatabaseToAttach(
        this ILogger logger,
        string databaseName,
        string reason);

    [LoggerMessage(
        EventId = 106,
        Level = LogLevel.Information,
        Message = "Database '{DatabaseName}' already exists")]
    private static partial void LogDatabaseExists(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 107,
        Level = LogLevel.Information,
        Message = "Skipped the custom creation script for database '{DatabaseName}': it has already completed")]
    private static partial void LogSkippedCreationScript(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 108,
        Level = LogLevel.Warning,
        Message = "Skipped the custom creation script for database '{DatabaseName}': it has changed since it completed on this database, which is kept. Remove the data volume or the container, or drop the function AtcAspireCreationCompleted(), to run it again")]
    private static partial void LogSkippedChangedCreationScript(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 109,
        Level = LogLevel.Debug,
        Message = "Stopped creating database '{DatabaseName}': the AppHost is stopping")]
    private static partial void LogStoppedCreatingDatabase(
        this ILogger logger,
        string databaseName);

    [LoggerMessage(
        EventId = 110,
        Level = LogLevel.Error,
        Message = "Failed to create database '{DatabaseName}'")]
    private static partial void LogFailedToCreateDatabase(
        this ILogger logger,
        Exception exception,
        string databaseName);
}