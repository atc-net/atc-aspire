# Introduction

[![NuGet Version](https://img.shields.io/nuget/v/atc.aspire.testing.svg?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/atc.aspire.testing)

Helpers for testing [Aspire](https://aspire.dev) AppHosts and resources with [xunit.v3](https://xunit.net/):

- A fixture that starts your AppHost once for a test class or collection, with the AppHost's and the resources' logs in the test output, and with its own containers and volumes, so the tests can't touch the data you develop with.
- A builder for an application built inside a test, with random ports, unique resource names and no dashboard.
- Waiting until a resource has logged a text.
- Starting a resource, e.g. a job added with `WithExplicitStart()`, and waiting for that run's exit code.

# Table of Content

- [Introduction](#introduction)
- [Table of Content](#table-of-content)
- [Getting Started](#getting-started)
  - [Installation](#installation)
  - [The test project](#the-test-project)
- [Testing an AppHost](#testing-an-apphost)
  - [One AppHost for a test class](#one-apphost-for-a-test-class)
  - [One AppHost for several test classes](#one-apphost-for-several-test-classes)
  - [What the fixture does](#what-the-fixture-does)
  - [Containers and volumes of its own](#containers-and-volumes-of-its-own)
  - [Changing the AppHost for the tests](#changing-the-apphost-for-the-tests)
- [Building an application in a test](#building-an-application-in-a-test)
- [Waiting for a log text](#waiting-for-a-log-text)
- [Running a resource and waiting for its exit](#running-a-resource-and-waiting-for-its-exit)
- [Logs in the test output](#logs-in-the-test-output)
- [API](#api)
- [Requirements](#requirements)
- [How to contribute](#how-to-contribute)

# Getting Started

## Installation

Install the package in your test project via NuGet:

```sh
dotnet add package Atc.Aspire.Testing
```

## The test project

- The package doesn't bring an xunit runner: add `xunit.v3` and the runner you use (`xunit.runner.visualstudio`, or Microsoft Testing Platform), as for any xunit.v3 test project.
- Reference your AppHost project, so the test project gets its `Projects` type, e.g. `Projects.MyApp_AppHost`. Both the fixture and the builder take that type.

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\MyApp.AppHost\MyApp.AppHost.csproj" />
</ItemGroup>
```

Tests that start an AppHost with containers need Docker (or Podman) running.

# Testing an AppHost

`AspireIntegrationTestFixture<TEntryPoint>` builds and starts your AppHost and stops it when the tests are done. It runs the AppHost's own code, but with [containers and volumes of its own](#containers-and-volumes-of-its-own). `TEntryPoint` is the AppHost's `Projects` type.

## One AppHost for a test class

Use it as a class fixture:

```csharp
public sealed class ApiTests(AspireIntegrationTestFixture<Projects.MyApp_AppHost> fixture)
    : IClassFixture<AspireIntegrationTestFixture<Projects.MyApp_AppHost>>
{
    [Fact]
    public async Task GetTodos_ReturnsOk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await fixture.ResourceNotificationService
            .WaitForResourceHealthyAsync("apiservice", cancellationToken)
            .WaitAsync(TimeSpan.FromMinutes(5), cancellationToken);

        using var httpClient = fixture.CreateHttpClient("apiservice");

        var response = await httpClient.GetAsync("/todo", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
```

## One AppHost for several test classes

Starting an AppHost takes time, e.g. while containers start. To start it once for several test classes, use a collection fixture:

```csharp
[CollectionDefinition(Name)]
public sealed class AppHostCollection : ICollectionFixture<AspireIntegrationTestFixture<Projects.MyApp_AppHost>>
{
    public const string Name = "AppHost";
}

[Collection(AppHostCollection.Name)]
public sealed class ApiTests(AspireIntegrationTestFixture<Projects.MyApp_AppHost> fixture)
{
    // ...
}
```

The test classes of a collection don't run in parallel, so tests that change shared state, e.g. data in a database resource, don't interfere.

## What the fixture does

- `App` is the started `DistributedApplication`, and `ResourceNotificationService` its notification service, e.g. for `WaitForResourceHealthyAsync`.
- `CreateHttpClient(resourceName)` gives an `HttpClient` for a resource's endpoint.
- Starting the AppHost times out after 10 minutes.
- The AppHost's logs and the resources' console logs go to the running test's output; see [Logs in the test output](#logs-in-the-test-output). With the environment variable `RUNNER_DEBUG=1`, e.g. when re-running a GitHub Actions job with debug logging, the level is `Trace` instead of `Information`.
- `HttpClient`s get no resilience handler. A handler would retry a failing request, health checks included, and hide a failing resource behind the retries.
- An error while the AppHost stops doesn't fail the tests.

## Containers and volumes of its own

**Tests always get their own containers, with new and empty volumes.** They never write to the volumes of the AppHost you develop with, and there is nothing to set up.

### Why the tests don't use your volumes

An AppHost for development usually keeps its data, so you don't have to start over every time you run it:

```csharp
builder.AddPostgres("postgres")
    .WithDataVolume("myapp-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .AddDatabase("tododb");
```

That is just what you want while developing, and just what you don't want in a test. If the tests used `myapp-data` too, a database container for the tests and one for development could write to the same files at the same time. A database isn't made for that: it can corrupt the data so badly that it doesn't start again.

"Then I'll stop the AppHost before I run the tests" sounds like the answer, but it isn't enough. **A persistent container keeps running after its AppHost has stopped**: that is what the persistent lifetime is for. You would have to stop the AppHost, and then find and stop its containers, before every test run. So would everyone on the team, and every tool and AI agent that runs `dotnet test`. Forgetting it once can cost you your database.

With volumes of its own, a test run:

- **Can't damage your data.** Whatever a test writes, deletes or breaks, `myapp-data` isn't involved.
- **Gives the same result everywhere.** Every run starts empty, on your machine, on a colleague's and on a build server. A test can't pass only because of a row you added by hand last week.
- **Cleans up after itself.** The containers and volumes are removed when the tests are done.

The price is that the AppHost or the tests have to create the data the tests need. The tables, for example, can come from a migration job in the AppHost.

### Example

The database in this test is empty when it starts, so the test creates its own data and knows exactly what to expect:

```csharp
public sealed class CreateTodoTests(AspireIntegrationTestFixture<Projects.MyApp_AppHost> fixture)
    : IClassFixture<AspireIntegrationTestFixture<Projects.MyApp_AppHost>>
{
    [Fact]
    public async Task CreatedTodo_IsTheOnlyTodo()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResourceNotificationService.WaitForResourceHealthyAsync("apiservice", cancellationToken);
        using var httpClient = fixture.CreateHttpClient("apiservice");

        await httpClient.PostAsJsonAsync("/todo", new { Title = "Buy milk" }, cancellationToken);
        var todos = await httpClient.GetFromJsonAsync<List<Todo>>("/todo", cancellationToken);

        // Exactly one, however many todos there are in 'myapp-data'.
        Assert.Single(todos!);
    }
}
```

### What the fixture changes

The fixture changes the resources when the AppHost calls `builder.Build()`, after it has added them:

| In the AppHost | In the test run |
|---|---|
| A persistent lifetime, on any resource | A session lifetime: the resource is removed when the fixture is disposed. |
| A container name (`WithContainerName`) | A unique name. |
| A named volume (`WithVolume`, `WithDataVolume`) | A new, empty volume named `{volume}-{random}`. Containers that share a volume share the new one, and a container that is restarted keeps it. It is removed when the fixture is disposed. |
| A named volume that is only mounted read-only | The same volume: the test run can't change it. |
| A bind mount (`WithBindMount`, `WithDataBindMount`) | The same directory, as it often has configuration or seed files. |

If a test run is killed, e.g. when you stop the debugger, its containers are removed but its volumes are left behind. Remove them with `docker volume rm`.

### Running the tests while the AppHost is running

Your volumes are safe, but some tests can still fail, because a few things can't be used twice at the same time. If that happens, stop the AppHost and run the tests again, or [change the resource for the tests](#changing-the-apphost-for-the-tests):

- **Fixed ports without a proxy.** Aspire gives endpoints random ports in a test run, but not an endpoint with `isProxied: false` and a fixed port. Its container can't start while the AppHost uses the port.
- **Tools that allow one process per folder.** The projects and apps run from the same source folders. Vite's dev server, for example, stops with "Found another Vite dev process for this project".

These are shared with the AppHost, so don't let the tests write to them:

- The directories of writable bind mounts.
- The local directory Aspire gives a project or executable for `WithVolume(name, target, env)`.

And two things to know about the AppHost's own code:

- A container that finds another one by the name from `WithContainerName` can't find it in a test run. Use the resource's name instead, which works in both.
- Containers and volumes that are added after `builder.Build()`, e.g. in a `BeforeStartEvent` handler, are not changed. They are the AppHost's own.

## Changing the AppHost for the tests

The fixture runs the AppHost's own code, but a test run sometimes needs something different: another setting, or one resource less. Derive from the fixture and override one of these methods, so the AppHost needs no code for the tests:

| Method | When the fixture calls it | Use it to |
|---|---|---|
| `ConfigureBuilder` | After the AppHost has called `DistributedApplication.CreateBuilder(args)`, before it adds its resources. | Set configuration the AppHost reads, or add services. |
| `ConfigureResources` | When the AppHost calls `builder.Build()`, after it has added all its resources. | Change, add or remove resources. |

For example, a fixture that sets a parameter and leaves out a resource the tests don't need:

```csharp
public sealed class MyAppFixture : AspireIntegrationTestFixture<Projects.MyApp_AppHost>
{
    protected override void ConfigureBuilder(DistributedApplicationBuilder applicationBuilder)
        => applicationBuilder.Configuration["Parameters:api-key"] = "test-key";

    protected override void ConfigureResources(DistributedApplicationBuilder applicationBuilder)
    {
        var adminTool = applicationBuilder.Resources.Single(x => x.Name == "admin-tool");
        applicationBuilder.Resources.Remove(adminTool);
    }
}
```

Both methods are empty in the fixture, so there is no base method to call. The fixture gives the test run its own containers and volumes after `ConfigureResources`, so that includes the resources you add or change there.

# Building an application in a test

`TestDistributedApplicationBuilder.Create<TAppHost>(...)` gives a builder for an application you build in the test itself, e.g. to test a hosting integration:

```csharp
public sealed class KustainerTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Kustainer_Starts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var builder = TestDistributedApplicationBuilder.Create<Projects.MyApp_AppHost>(output);
        var kustainer = builder.AddKustainer();

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        await app.WaitForTextAsync("Connect to this node by using the connection string", kustainer.Resource.Name, cancellationToken);
    }
}
```

The builder:

- Has none of the AppHost's resources: only the ones the test adds.
- Gives the resources random ports and a unique name suffix, so tests can run side by side, and deletes them when the application stops.
- Runs without a dashboard, in the `Development` environment.
- Adds an `HttpClient` without a resilience handler.
- With `ITestOutputHelper`, writes the logs to the test's output, `Aspire.Hosting` at `Trace`.

Dispose the builder (`await using`): it watches the configuration files, and the watchers are only released when the builder is disposed.

`TAppHost` is the `Projects` type of an AppHost project the test project references. Aspire 13 needs an AppHost assembly to run an application: the Aspire.AppHost.Sdk writes the location of DCP, the orchestrator that runs the resources, into it. The builder takes that location from your AppHost; nothing else of the AppHost is used. `Create<TAppHost>(DistributedApplicationOperation.Publish)` creates a builder in publish mode instead.

# Waiting for a log text

`WaitForTextAsync` waits until a resource logs a line that contains a text (ignoring case), any of several texts, or matches a predicate. `WaitForAllTextAsync` waits until every text has been logged:

```csharp
await app.WaitForTextAsync("Application started", "apiservice", cancellationToken);

await app.WaitForAllTextAsync(["Migrations applied", "Seed data loaded"], "migrator", cancellationToken);

await app.WaitForTextAsync(line => line.StartsWith("Ready", StringComparison.Ordinal), cancellationToken: cancellationToken);
```

Without a resource name, the lines of every resource count. The wait is canceled when the cancellation token is canceled or the application stops first.

# Running a resource and waiting for its exit

`StartAndWaitForExitAsync` starts a resource, as the Start command on the dashboard does, and waits until that run exits. It returns the exit code:

```csharp
// In the AppHost: builder.AddProject<Projects.NightlyJob>("nightly-job").WithExplicitStart();

var exitCode = await fixture.App.StartAndWaitForExitAsync("nightly-job", TimeSpan.FromMinutes(5), cancellationToken);

Assert.Equal(0, exitCode);
```

A resource can be started again, e.g. to run a job twice in one test. A resource that ran before keeps its earlier state until the new run ends, so the wait only accepts a run that ended after the start.

It throws `InvalidOperationException` when the resource doesn't start, or ends without an exit code, and `TimeoutException` when the run doesn't exit within the timeout.

# Logs in the test output

The fixture and the builder write logs to the running test's output with [MartinCostello.Logging.XUnit.v3](https://github.com/martincostello/xunit-logging):

- The AppHost's own logs, e.g. `Aspire.Hosting.Dcp` while resources start.
- Every resource's console output, once, under the category `{AppHost}.Resources.{resource}`. Aspire forwards it to the AppHost's logging itself.

To see less from an application built in the test, add a filter: `builder.Services.AddLogging(logging => logging.AddFilter("Aspire.Hosting.Dcp", LogLevel.Warning))`.

# API

| Member | Description |
|---|---|
| `AspireIntegrationTestFixture<TEntryPoint>` | An xunit class or collection fixture that starts the AppHost `TEntryPoint`. |
| `AspireIntegrationTestFixture.ConfigureBuilder(DistributedApplicationBuilder applicationBuilder)` | Override it to change the builder before the AppHost adds its resources. |
| `AspireIntegrationTestFixture.ConfigureResources(DistributedApplicationBuilder applicationBuilder)` | Override it to change, add or remove resources after the AppHost has added its own. |
| `AspireIntegrationTestFixture.App` | The started `DistributedApplication`. |
| `AspireIntegrationTestFixture.ResourceNotificationService` | The application's `ResourceNotificationService`. |
| `TestDistributedApplicationBuilder.Create<TAppHost>(ITestOutputHelper testOutputHelper, params string[] args)` | A builder for an application built in the test, logging to the test output. |
| `TestDistributedApplicationBuilder.Create<TAppHost>(params string[] args)` | The same, without logging. |
| `TestDistributedApplicationBuilder.Create<TAppHost>(Action<DistributedApplicationOptions>? configureOptions, ITestOutputHelper? testOutputHelper = null)` | The same, with your own `DistributedApplicationOptions`. |
| `TestDistributedApplicationBuilder.Create<TAppHost>(DistributedApplicationOperation operation)` | A builder in run or publish mode. |
| `WaitForTextAsync(this DistributedApplication app, string logText, string? resourceName = null, CancellationToken cancellationToken = default)` | Waits until a resource logs the text. Overloads take several texts or a predicate. |
| `WaitForAllTextAsync(this DistributedApplication app, IEnumerable<string> logTexts, string? resourceName = null, CancellationToken cancellationToken = default)` | Waits until every text has been logged. |
| `StartAndWaitForExitAsync(this DistributedApplication app, string resourceName, TimeSpan timeout, CancellationToken cancellationToken)` | Starts a resource and returns the exit code of that run. |

Everything is in the `Atc.Aspire.Testing` namespace.

# Requirements

* [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
* [Aspire 13.6](https://aspire.dev/get-started/prerequisites/)
* [xunit.v3](https://xunit.net/)

# How to contribute

[Contribution Guidelines](https://atc-net.github.io/introduction/about-atc#how-to-contribute)
