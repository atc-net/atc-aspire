namespace Atc.Aspire.Testing.Tests;

/// <summary>
/// Reads the containers and volumes that exist, from the Docker CLI, as another AppHost on the machine sees them.
/// </summary>
internal static class ContainerCli
{
    public static async Task<JsonElement> InspectContainerAsync(
        string container,
        CancellationToken cancellationToken)
    {
        var (exitCode, output) = await RunAsync(["container", "inspect", container], cancellationToken);
        exitCode.Should().Be(0, "the container '{0}' should exist", container);

        using var document = JsonDocument.Parse(output);
        return document.RootElement[0].Clone();
    }

    public static async Task<bool> ContainerExistsAsync(
        string container,
        CancellationToken cancellationToken)
        => (await RunAsync(["container", "inspect", container], cancellationToken)).ExitCode == 0;

    public static async Task<bool> VolumeExistsAsync(
        string volume,
        CancellationToken cancellationToken)
        => (await RunAsync(["volume", "inspect", volume], cancellationToken)).ExitCode == 0;

    public static Task RemoveContainerAsync(
        string container,
        CancellationToken cancellationToken)
        => RunAsync(["container", "rm", "--force", container], cancellationToken);

    public static Task RemoveVolumeAsync(
        string volume,
        CancellationToken cancellationToken)
        => RunAsync(["volume", "rm", "--force", volume], cancellationToken);

    private static async Task<(int ExitCode, string Output)> RunAsync(
        string[] arguments,
        CancellationToken cancellationToken)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo("docker", arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        process.Start();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        await error;

        return (process.ExitCode, await output);
    }
}