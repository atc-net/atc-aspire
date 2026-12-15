# Introduction

[![NuGet Version](https://img.shields.io/nuget/v/atc.aspire.hosting.svg?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/atc.aspire.hosting)

General-purpose extension methods for the [Aspire](https://aspire.dev) AppHost:

- An external service, e.g. another team's API, whose target the AppHost asks for when it starts: a local instance, a shared environment, or whatever targets you offer.
- A reference to an external service that sets the base address of the resource's client and shows the external service under the resource on the dashboard.
- A reference to a resource with a connection string that also waits for it.

# Table of Content

- [Introduction](#introduction)
- [Table of Content](#table-of-content)
- [Getting Started](#getting-started)
  - [Installation](#installation)
  - [Usage](#usage)
- [External services with targets](#external-services-with-targets)
  - [Adding an external service](#adding-an-external-service)
  - [Referencing an external service](#referencing-an-external-service)
  - [Changing the target](#changing-the-target)
- [Referencing and waiting](#referencing-and-waiting)
- [API](#api)
- [Requirements](#requirements)
- [How to contribute](#how-to-contribute)

# Getting Started

## Installation

Install the package via NuGet:

```sh
dotnet add package Atc.Aspire.Hosting
```

## Usage

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var catalog = builder.AddExternalServiceWithTargets(
    "catalog",
    "catalog-api-target-url",
    "Catalog API",
    new("LOCAL", "https://localhost:5001"),
    new("DEV", "https://api.catalog.dev.example.com"));

var cache = builder.AddRedis("cache");

builder
    .AddProject<Projects.Api>("api")
    .WithExternalServiceReference(catalog, "CatalogServiceClient")
    .WithReferenceAndWaitFor(cache);

await builder.Build().RunAsync();
```

The extension methods are in the `Aspire.Hosting` namespace, so an AppHost needs no extra `using`.

# External services with targets

## Adding an external service

`AddExternalServiceWithTargets` adds an [external service](https://aspire.dev/app-host/external-services/) whose URL is a parameter:

- The AppHost asks for the URL as a choice between the targets, in the order given. The prompt is labelled "{displayName} Target Environment", e.g. "Catalog API Target Environment".
- The choice is kept like any other parameter value, under `Parameters:{parameterName}`, e.g. in the AppHost's user secrets. So it is only asked for again when that value is removed.
- The parameter is hidden on the dashboard, so the resource list only shows the external service.
- The external service gets an HTTP health check on `/health`.

Keep `parameterName` stable. Renaming it means everyone is asked for the target again.

A target's URL must be an absolute `http` or `https` URL. With a single target, write its type, e.g. `new ExternalServiceTarget("DEV", "https://...")`, because C# doesn't allow a lone `new(...)` as a `params` argument.

## Referencing an external service

`WithExternalServiceReference` makes a resource use the external service:

- It adds the service discovery reference (`services__{name}__...`), as `WithReference` does.
- It sets `{serviceClientSectionName}__BaseAddress` to the external service's URL, e.g. `CatalogServiceClient__BaseAddress`, for a client bound to the `CatalogServiceClient` configuration section.
- With `showAsChild: true`, it shows the external service as a child of the resource on the dashboard. A resource has one parent only, so when several resources reference the same external service, pass `showAsChild: true` for at most one of them.

```csharp
builder
    .AddProject<Projects.Api>("api")
    .WithExternalServiceReference(catalog, "CatalogServiceClient");

builder
    .AddAzureFunctionsProject<Projects.Functions>("functions")
    .WithExternalServiceReference(catalog, "CatalogServiceClient", showAsChild: true);
```

The resource doesn't wait for the external service. A local instance that isn't running, or a shared environment that is down, doesn't stop the resource from starting; the dashboard shows the external service as unhealthy.

## Changing the target

To choose a different target, remove the stored value and restart the AppHost:

```powershell
dotnet user-secrets remove "Parameters:catalog-api-target-url"
```

Or set it directly:

```powershell
dotnet user-secrets set "Parameters:catalog-api-target-url" "https://localhost:5001"
```

# Referencing and waiting

`WithReferenceAndWaitFor` does `WithReference` and `WaitFor` in one call, for a resource with a connection string:

```csharp
builder
    .AddProject<Projects.Api>("api")
    .WithReferenceAndWaitFor(cache)              // ConnectionStrings__cache
    .WithReferenceAndWaitFor(eventHub, "events"); // ConnectionStrings__events
```

The connection string is named after the source resource, or `connectionName` when given.

# API

| Method | Description |
|---|---|
| `AddExternalServiceWithTargets(name, parameterName, displayName, params ExternalServiceTarget[] targets)` | Adds an external service whose URL is chosen between the targets when the AppHost starts. |
| `WithExternalServiceReference(externalService, serviceClientSectionName, showAsChild = false)` | References the external service and sets `{serviceClientSectionName}__BaseAddress`. |
| `WithReferenceAndWaitFor(source, connectionName = null)` | References a resource with a connection string and waits for it. |

`ExternalServiceTarget(string Name, Uri Url)` is a target. It also has a constructor that takes the URL as a string.

# Requirements

* [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
* [Aspire 13.6 or later](https://aspire.dev/get-started/prerequisites/)

# How to contribute

[Contribution Guidelines](https://atc-net.github.io/introduction/about-atc#how-to-contribute)

[Coding Guidelines](https://atc-net.github.io/introduction/about-atc#coding-guidelines)