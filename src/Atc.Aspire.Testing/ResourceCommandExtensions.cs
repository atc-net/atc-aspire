namespace Atc.Aspire.Testing;

/// <summary>
/// Extension methods for running resources of a started <see cref="DistributedApplication"/> from a test.
/// </summary>
public static class ResourceCommandExtensions
{
    /// <summary>
    /// Starts a resource, e.g. one added with <c>WithExplicitStart()</c>, and waits for that run to exit.
    /// </summary>
    /// <param name="app">The started application.</param>
    /// <param name="resourceName">The name of the resource to start.</param>
    /// <param name="timeout">How long to wait for the run to exit.</param>
    /// <param name="cancellationToken">Cancels the start and the wait.</param>
    /// <returns>The exit code of the run.</returns>
    /// <exception cref="InvalidOperationException">The resource didn't start, or its run ended without an exit code.</exception>
    /// <exception cref="TimeoutException">The run didn't exit within <paramref name="timeout"/>.</exception>
    /// <remarks>
    /// A resource that ran before keeps its earlier terminal state until the new run ends, so the wait only accepts
    /// a terminal state whose stop time is after the start.
    /// </remarks>
    public static async Task<int> StartAndWaitForExitAsync(
        this DistributedApplication app,
        string resourceName,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentException.ThrowIfNullOrEmpty(resourceName);

        var startedUtc = DateTime.UtcNow;

        var result = await app.Services
            .GetRequiredService<ResourceCommandService>()
            .ExecuteCommandAsync(resourceName, KnownResourceCommands.StartCommand, cancellationToken)
            .ConfigureAwait(false);

        if (!result.Success)
        {
            throw new InvalidOperationException($"The resource '{resourceName}' didn't start: {result.Message}");
        }

        var finished = await app.Services
            .GetRequiredService<ResourceNotificationService>()
            .WaitForResourceAsync(
                resourceName,
                e => KnownResourceStates.TerminalStates.Contains(e.Snapshot.State?.Text, StringComparer.Ordinal) &&
                     e.Snapshot.StopTimeStamp > startedUtc,
                cancellationToken)
            .WaitAsync(timeout, cancellationToken)
            .ConfigureAwait(false);

        if (string.Equals(finished.Snapshot.State?.Text, KnownResourceStates.FailedToStart, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The resource '{resourceName}' failed to start.");
        }

        return finished.Snapshot.ExitCode
               ?? throw new InvalidOperationException($"The resource '{resourceName}' ended without an exit code.");
    }
}