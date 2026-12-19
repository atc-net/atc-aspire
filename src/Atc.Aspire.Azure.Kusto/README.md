# Introduction

[![NuGet Version](https://img.shields.io/nuget/v/atc.aspire.azure.kusto.svg?logo=nuget&style=for-the-badge)](https://www.nuget.org/packages/atc.aspire.azure.kusto)

The `Atc.Aspire.Azure.Kusto` package provides an Aspire Client Integration for Azure Data Explorer (Kusto), wrapping the [Atc.Kusto](https://github.com/atc-net/atc-kusto) package. It simplifies integration by providing configuration-driven setup and health checks.

# Table of Content

- [Introduction](#introduction)
- [Table of Content](#table-of-content)
- [Getting Started](#getting-started)
  - [Installation](#installation)
  - [Wire-Up](#wire-up)
  - [Usage](#usage)
  - [Configuration](#configuration)
    - [Using a Connection String](#using-a-connection-string)
    - [Using Aspire Configuration](#using-aspire-configuration)
    - [Inline Configuration](#inline-configuration)
- [Upgrading to Atc.Kusto 5.0](#upgrading-to-atckusto-50)
- [Requirements](#requirements)
- [How to contribute](#how-to-contribute)

# Getting Started

## Installation

Install the package via NuGet:

```sh
dotnet add package Atc.Aspire.Azure.Kusto
```

## Wire-Up

Register the Azure Data Explorer client in your Program.cs:

```csharp
builder.ConfigureAzureDataExplorer("kusto");
```

This will configure the integration using the ConnectionStrings:kusto entry in your application configuration.

## Usage

After registration, you can inject IKustoProcessor into your services:

For more information on consuming the IKustoProcessor, refer to the [Atc.Kusto documentation](https://github.com/atc-net/atc-kusto).

```csharp
public class MyService(IKustoProcessor kustoProcessor)
{
    public async Task ProcessQueryAsync(CancellationToken cancellationToken)
    {
        var result = await kustoProcessor.ExecuteQuery(
            new TodoQuery(),
            cancellationToken);
        Console.WriteLine(result);
    }
}
```

## Configuration

### Using a Connection String

Provide the Kusto connection string under ConnectionStrings in your configuration:

```json
{
    "ConnectionStrings": {
        "kusto": "https://your-cluster.kusto.windows.net"
    }
}
```

The connection string may be a plain cluster URI, or a Kusto connection string that also carries the database via `Initial Catalog`. When present, the database name is resolved automatically (no need to set `DatabaseName` separately):

```json
{
    "ConnectionStrings": {
        "kusto": "https://your-cluster.kusto.windows.net;Initial Catalog=MyDatabase"
    }
}
```

> When using the `Atc.Aspire.Hosting.Azure.Kusto` package, a referenced database resource supplies this format automatically, so `builder.ConfigureAzureDataExplorer("kusto")` resolves both the host address and the database name with no extra configuration.

### Using Aspire Configuration

Alternatively, configure settings under the Aspire:Kusto:Client section:

```json
{
  "Aspire": {
    "Kusto": {
      "Client": {
        "HostAddress": "https://your-cluster.kusto.windows.net",
        "DatabaseName": "MyDatabase",
        "DisableHealthChecks": false,
        "HealthCheckTimeout": 4000
      }
    }
  }
}
```

### Inline Configuration

You can also configure settings inline when registering the service:

```csharp
builder.ConfigureAzureDataExplorer("kusto", settings =>
{
    settings.DatabaseName = "MyDatabase";
});
```

# Upgrading to Atc.Kusto 5.0

This package now depends on Atc.Kusto 5.0. Your code uses Atc.Kusto's types (`IKustoProcessor`, your queries), so the breaking changes in Atc.Kusto 4.0 and 5.0 reach you when you update this package:

- **Failed and cancelled queries throw.** `ExecuteQuery` and `ExecutePagedQuery` throw the Kusto SDK's exception when a query fails, and `OperationCanceledException` when it is cancelled, instead of returning `null` (4.0).
- **Custom result mapping gets the serializer settings.** `IKustoQuery<T>.ReadResult` and `IKustoStreamingQuery<T>.MapRecord` take a second `JsonSerializerOptions` parameter; pass it on, e.g. `reader.ReadObjects<Team>(serializerOptions)` (4.0).
- **Streaming queries map records.** `IKustoStreamingQuery<T>.MapDataRow(DataRow)` is replaced by `MapRecord(IDataRecord)`, and `AtcStreamingQueryOptions.ProgressiveEnabled` defaults to `false` (4.0).
- **Paging tokens changed.** Continuation tokens from earlier versions are rejected (4.0).
- **`MapDataRow<T>()` on `DataRow` is removed.** Use `table.CreateDataReader()` and `ReadObjects<T>` (5.0).
- **`QueryTimeout` is validated.** Zero, negative or above 1 hour throws `ArgumentOutOfRangeException` (5.0).

See [Upgrading to 5.0](https://github.com/atc-net/atc-kusto#upgrading-to-50) and [Upgrading to 4.0](https://github.com/atc-net/atc-kusto#upgrading-to-40) in the Atc.Kusto README for the details.

# Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [Aspire 13.6 or later](https://aspire.dev/get-started/prerequisites/)

# How to contribute

[Contribution Guidelines](https://atc-net.github.io/introduction/about-atc#how-to-contribute)

[Coding Guidelines](https://atc-net.github.io/introduction/about-atc#coding-guidelines)