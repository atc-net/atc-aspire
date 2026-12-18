# Introduction

[![NuGet Version](https://img.shields.io/nuget/v/atc.aspire.testing.svg?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/atc.aspire.testing)

Helpers for testing [Aspire](https://aspire.dev) AppHosts and resources with [xunit.v3](https://xunit.net/):

- A fixture that starts your AppHost once for a test class or collection, with the AppHost's and the resources' logs in the test output.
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

`AspireIntegrationTestFixture<TEntryPoint>` builds and starts your AppHost, as `dotnet run` would, and stops it when the tests are done. `TEntryPoint` is the AppHost's `Projects` type.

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
