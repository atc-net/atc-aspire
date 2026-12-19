# Introduction

[![NuGet Version](https://img.shields.io/nuget/v/atc.aspire.hosting.azure.kusto.svg?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/atc.aspire.hosting.azure.kusto)

The `Atc.Aspire.Hosting.Azure.Kusto` package provides an Aspire Hosting Integration for running Azure Data Explorer ([Kusto Emulator](https://learn.microsoft.com/en-us/azure/data-explorer/kusto-emulator-overview)) containers within a .NET Aspire distributed application. It enables easy setup of Kusto instances with databases, creation scripts, health checks, connection string handling, dashboard commands, and default configurations.

# Table of Content

- [Introduction](#introduction)
- [Table of Content](#table-of-content)
- [Getting Started](#getting-started)
  - [Installation](#installation)
  - [Wire-Up](#wire-up)
  - [Databases](#databases)
    - [Creation Scripts](#creation-scripts)
  - [Configuration](#configuration)
    - [Using a Custom Port](#using-a-custom-port)
    - [Configuring Data Volumes](#configuring-data-volumes)
  - [Connection Properties](#connection-properties)
  - [Dashboard Commands](#dashboard-commands)
  - [HealthChecks](#healthchecks)
- [Requirements](#requirements)
- [How to contribute](#how-to-contribute)

# Getting Started

## Installation

Install the package via NuGet:

```sh
dotnet add package Atc.Aspire.Hosting.Azure.Kusto
```

## Wire-Up

Register a Kusto emulator container in your AppHost's Program.cs:

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var kusto = builder.AddKustainer("kusto-emulator");

builder.Build().Run();
```

This will configure the emulator with a default HTTP port and a pinned emulator image tag, and include it in your distributed application.

If your service needs access to the emulator, reference it in your project:

```csharp
var myService = builder.AddProject<Projects.MyService>().WithReference(kusto);
```

Your MyService project can now resolve the Kusto connection string automatically.

## Databases

Add one or more read-write databases to the emulator. Each database is created automatically once the emulator becomes healthy and is exposed as its own resource with its own connection string (which includes an `Initial Catalog`), so it can be referenced directly by a consuming project:

```csharp
var kusto = builder.AddKustainer();

var database = kusto.AddDatabase("kusto", "todo");

builder.AddProject<Projects.MyService>("apiservice")
    .WithReference(database)
    .WaitFor(database);
```

The second `databaseName` argument is optional and defaults to the resource name. The emulator also has a built-in database, `KustoContainerResource.DefaultDbName` (`NetDefaultDB`); it lives inside the container, so `WithDataVolume` doesn't keep its data.

### Creation Scripts

Use `WithCreationScript` to run a KQL script against the database once it is created — for example to create tables and seed data. The script runs once per database: when it has completed, the database is marked with the function `AtcAspireCreationCompleted()` in the folder `atc-aspire`, and a database that is kept — on a data volume, or in a container with a persistent lifetime — doesn't run it again. A script that failed or was interrupted runs again on the next start, and a temporary error from the emulator can also make it run again, so write commands that can be repeated, such as `.create-merge`, `.create-or-alter` and `.set-or-replace`. The function holds a hash of the script: if the script has changed since it completed on a kept database, it doesn't run, and a warning in the database's log says so. To run the script again, drop the function or remove the volume:

```csharp
var database = kusto
    .AddDatabase("kusto", "todo")
    .WithCreationScript(
        """
        .set-or-replace Todo <|
            datatable(Id: int, Title: string, Description: string, Status: string, Created: datetime, Priority: string, Closed: datetime)
            [
                1, "Watch Netflix", "Watch the new show", "Pending", datetime(2025-01-28T10:00:00Z), "Low", datetime(null),
                2, "Make food", "Try out the new dish from the Netflix show", "Pending", datetime(2025-01-27T15:30:00Z), "Medium", datetime(null),
                3, "Coding", "Code up the new feature in atc-aspire kusto package", "Ended", datetime(2025-01-26T09:15:00Z), "High", datetime(2025-01-27T12:00:00Z)
            ]
        """);
```

The database itself is always created first; the creation script then runs against it, so the script only needs to define tables, functions, or data.

`WithCreationScript` runs its script as one control command. To run several commands, use `WithCreationScripts`. It runs them in order as one `.execute database script` that stops at the first command that fails:

```csharp
var database = kusto
    .AddDatabase("kusto", "iot")
    .WithCreationScripts(
        ".create-merge table Telemetry (DeviceId: string, Timestamp: datetime, Value: real)",
        ".create-or-alter function LatestTelemetry() { Telemetry | summarize arg_max(Timestamp, *) by DeviceId }");
```

A later call to `WithCreationScript` or `WithCreationScripts` replaces the script.

When the script fails, the database doesn't turn healthy: the error is logged on the database resource and its state becomes `FailedToStart`, so a resource that waits for it with `WaitFor(database)` doesn't start.

## Configuration

### Using a Custom Port

By default, the emulator runs on port 8080. You can override this by specifying a custom port:

```csharp
var kusto = builder.AddKustainer("kusto-emulator", httpPort: 9090);
```

### Configuring Data Volumes

To keep the databases and their data between AppHost runs, add a named volume. It is mounted at `/kustodata`, where the databases are persisted. When the container is recreated, each database is attached from the volume, and its creation script only runs again if it didn't complete before (if the script has changed since, a warning says so); remove the volume to start over.

```csharp
kusto.WithDataVolume();
```

Alternatively, specify a custom volume name:

```csharp
kusto.WithDataVolume("my-kusto-data");
```

## Connection Properties

Connection information is exposed as structured properties on the Aspire dashboard. The emulator resource publishes its cluster `Uri`, and each database additionally publishes its `DatabaseName`, making it easy to inspect endpoints from the dashboard.

## Dashboard Commands

The emulator resource adds a command to the Aspire dashboard for opening the current cluster directly:

- **Open in Kusto Explorer (Desktop)** — launches the [Kusto.Explorer](https://learn.microsoft.com/en-us/azure/data-explorer/kusto/tools/kusto-explorer) desktop client (Windows only).

There is no command for the Azure Data Explorer web UI, because it doesn't work with the emulator.

## HealthChecks

The integration adds two-tier health checks automatically: one on the emulator resource, which is healthy once its default database (`NetDefaultDB`) answers a query, and one on each added database, which is healthy once the database has been created, its creation script has completed, and it answers a query. A built-in resilience pipeline retries transient failures while databases and scripts are being provisioned.

When creating a database or running its creation script fails, the error is logged on the database resource, its state becomes `FailedToStart`, and its health check stays unhealthy with the error as its description. So `WaitFor(database)` never lets a dependent resource start against a half-created database.

# Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [Aspire 13.6 or later](https://aspire.dev/get-started/prerequisites/)

# How to contribute

[Contribution Guidelines](https://atc-net.github.io/introduction/about-atc#how-to-contribute)

[Coding Guidelines](https://atc-net.github.io/introduction/about-atc#coding-guidelines)
