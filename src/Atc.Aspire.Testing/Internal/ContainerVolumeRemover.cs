namespace Atc.Aspire.Testing.Internal;

/// <summary>
/// Removes container volumes with the command line of the container runtime, as Aspire has no API for it.
/// </summary>
internal static class ContainerVolumeRemover
{
    /// <summary>
    /// The time to give the container runtime, so it can't keep a test run from ending.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private const int MaxAttempts = 5;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Removes the volumes. A volume that is still in use is tried again, as its container may be stopping.
    /// </summary>
    /// <param name="runtimeExecutable">The container runtime's executable, e.g. <c>docker</c>.</param>
    /// <param name="volumeNames">The volumes to remove; a volume that doesn't exist is ignored.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    /// <returns>A task that completes when the volumes are removed, or every attempt has failed.</returns>
    public static async Task RemoveAsync(
        string runtimeExecutable,
        IReadOnlyList<string> volumeNames,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await TryRemoveAsync(runtimeExecutable, volumeNames, cancellationToken))
            {
                return;
            }

            await Task.Delay(RetryDelay, cancellationToken);
        }

        TestContext.Current.SendDiagnosticMessage(
            $"The volumes of the test run were not removed: {string.Join(", ", volumeNames)}");
    }

    private static async Task<bool> TryRemoveAsync(
        string runtimeExecutable,
        IReadOnlyList<string> volumeNames,
        CancellationToken cancellationToken)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(runtimeExecutable, ["volume", "rm", "--force", .. volumeNames])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        process.Start();

        // Read both, so the process doesn't wait for room in a full pipe.
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(output, error);
        await process.WaitForExitAsync(cancellationToken);

        return process.ExitCode == 0;
    }
}