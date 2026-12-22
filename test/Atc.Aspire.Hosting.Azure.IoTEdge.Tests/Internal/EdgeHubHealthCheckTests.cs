namespace Atc.Aspire.Hosting.Azure.IoTEdge.Tests.Internal;

public sealed class EdgeHubHealthCheckTests : IDisposable
{
    private readonly DirectoryInfo certificateDirectory = Directory.CreateTempSubdirectory("atc-iotedge-healthcheck-tests-");
    private readonly EdgeHubCertificateFiles certificates;

    public EdgeHubHealthCheckTests()
        => certificates = EdgeHubCertificateGenerator.GenerateCertificates(
            Path.Combine(certificateDirectory.FullName, "device"),
            ["localhost"]);

    public void Dispose()
    {
        RemoveCertificatesFromWindowsStore();
        certificateDirectory.Delete(recursive: true);
    }

    [Fact]
    public async Task CheckHealthAsync_NothingListening_ReturnsUnhealthy()
    {
        // Arrange
        var healthCheck = new EdgeHubHealthCheck(GetFreePort(), certificates);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(HealthStatus.Unhealthy);
    }

    [Fact]
    public async Task CheckHealthAsync_ServerAcceptsTcpWithoutTls_ReturnsUnhealthy()
    {
        // Arrange
        // Like a published container port before edgeHub listens: the connection is accepted, then closed.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var server = AcceptAndCloseAsync(listener, TestContext.Current.CancellationToken);
        var healthCheck = new EdgeHubHealthCheck(((IPEndPoint)listener.LocalEndpoint).Port, certificates);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        await server;

        // Assert
        result.Status.Should().Be(HealthStatus.Unhealthy);
    }

    [Fact]
    public async Task CheckHealthAsync_ServerCompletesTlsHandshake_ReturnsHealthy()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var server = AcceptTlsAsync(listener, certificates, TestContext.Current.CancellationToken);
        var healthCheck = new EdgeHubHealthCheck(((IPEndPoint)listener.LocalEndpoint).Port, certificates);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        await server;

        // Assert
        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task CheckHealthAsync_ServerCertificateFromOtherDeviceCa_ReturnsUnhealthy()
    {
        // Arrange
        var otherCertificates = EdgeHubCertificateGenerator.GenerateCertificates(
            Path.Combine(certificateDirectory.FullName, "other-device"),
            ["localhost"]);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var server = AcceptTlsAsync(listener, otherCertificates, TestContext.Current.CancellationToken);
        var healthCheck = new EdgeHubHealthCheck(((IPEndPoint)listener.LocalEndpoint).Port, certificates);

        // Act
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // The server's side may or may not fail, depending on when the client rejects the certificate.
        await Task.WhenAny(server);

        // Assert
        result.Status.Should().Be(HealthStatus.Unhealthy);
    }

    private static async Task AcceptAndCloseAsync(
        TcpListener listener,
        CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
    }

    /// <summary>
    /// Like edgeHub: presents the server certificate together with the intermediate CA from the chain file.
    /// </summary>
    private static async Task AcceptTlsAsync(
        TcpListener listener,
        EdgeHubCertificateFiles serverCertificates,
        CancellationToken cancellationToken)
    {
        using var serverCertificate = X509CertificateLoader.LoadPkcs12FromFile(serverCertificates.ServerCertificateFile, password: null);
        var chain = new X509Certificate2Collection();
        chain.ImportFromPemFile(serverCertificates.ChainCertificateFile);

        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var sslStream = new SslStream(client.GetStream());
        await sslStream.AuthenticateAsServerAsync(
            new SslServerAuthenticationOptions
            {
                ServerCertificateContext = SslStreamCertificateContext.Create(serverCertificate, chain, offline: true),
            },
            cancellationToken);
    }

    /// <summary>
    /// Removes the CA certificates of this test from the Windows certificate store.
    /// </summary>
    /// <remarks>
    /// On Windows, <see cref="SslStreamCertificateContext"/> adds them to the store and leaves them there. Each test
    /// has new certificates with the same names, and with enough of them Windows can no longer build a chain.
    /// </remarks>
    private void RemoveCertificatesFromWindowsStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var added = new X509Certificate2Collection();

        foreach (var file in certificateDirectory.EnumerateFiles(EdgeHubCertificateFiles.ChainCertificateFileName, SearchOption.AllDirectories))
        {
            added.ImportFromPemFile(file.FullName);
        }

        // .NET uses the machine's store when it has access to it, and otherwise the user's.
        foreach (var location in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser })
        {
            using var store = new X509Store(StoreName.CertificateAuthority, location);

            try
            {
                store.Open(OpenFlags.ReadWrite);
            }
            catch (CryptographicException)
            {
                // No access to the machine's store, so .NET couldn't add anything to it either.
                continue;
            }

            // Does nothing for a certificate that isn't in the store.
            store.RemoveRange(added);
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}