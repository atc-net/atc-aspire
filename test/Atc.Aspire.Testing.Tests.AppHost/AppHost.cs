// The AppHost of the AspireIntegrationTestFixture tests: containers set up to keep their data between runs of the
// AppHost, as for development. They only sleep; the tests look at how the containers were created.
var builder = DistributedApplication.CreateBuilder(args);

const string image = "mcr.microsoft.com/azurelinux/base/core";
const string tag = "3.0";

// Exits on SIGTERM, which a plain 'sleep' as the container's first process ignores.
string[] sleep = ["-c", "trap 'exit 0' TERM; sleep infinity & wait"];

builder
    .AddContainer("persistent", image, tag)
    .WithEntrypoint("/bin/sh")
    .WithArgs(sleep)
    .WithContainerName("atc-aspire-testing-persistent")
    .WithVolume("atc-aspire-testing-data", "/data")
    .WithLifetime(ContainerLifetime.Persistent);

builder
    .AddContainer("shared-writer", image, tag)
    .WithEntrypoint("/bin/sh")
    .WithArgs(sleep)
    .WithVolume("atc-aspire-testing-shared", "/shared");

builder
    .AddContainer("shared-reader", image, tag)
    .WithEntrypoint("/bin/sh")
    .WithArgs(sleep)
    .WithVolume("atc-aspire-testing-shared", "/shared", isReadOnly: true);

await builder.Build().RunAsync();