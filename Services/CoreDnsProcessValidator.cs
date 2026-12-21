using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;

namespace SampleMvcApp.Services;

public interface ICoreDnsConfigValidator
{
    Task ValidateAsync(
        string corefile,
        IReadOnlyDictionary<string, string> zones,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Starts a short-lived, loopback-only CoreDNS process against staged files.
/// A failed parse/startup prevents the publisher from touching active files.
/// </summary>
public sealed class CoreDnsProcessValidator : ICoreDnsConfigValidator
{
    private readonly string _executable;

    public CoreDnsProcessValidator(IConfiguration configuration)
    {
        _executable = configuration["DNS_COREDNS_EXECUTABLE"] ?? "/usr/local/bin/coredns";
    }

    public async Task ValidateAsync(
        string corefile,
        IReadOnlyDictionary<string, string> zones,
        CancellationToken cancellationToken = default)
    {
        var root = Path.Combine(Path.GetTempPath(), "dns-check-" + Guid.NewGuid().ToString("N"));
        var zoneDirectory = Path.Combine(root, "zones");
        Directory.CreateDirectory(zoneDirectory);
        try
        {
            foreach (var zone in zones)
                await File.WriteAllTextAsync(Path.Combine(zoneDirectory, zone.Key + ".zone"), zone.Value, cancellationToken);

            var dnsPort = GetFreePort();
            var healthPort = GetFreePort();
            var readyPort = GetFreePort();
            var stagedCorefile = corefile
                .Replace(".:53 {", $"127.0.0.1:{dnsPort} {{", StringComparison.Ordinal)
                .Replace("directory /etc/coredns/zones", $"directory {zoneDirectory}", StringComparison.Ordinal)
                .Replace("health :8080", $"health 127.0.0.1:{healthPort}", StringComparison.Ordinal)
                .Replace("ready :8181", $"ready 127.0.0.1:{readyPort}", StringComparison.Ordinal);
            var stagedPath = Path.Combine(root, "Corefile");
            await File.WriteAllTextAsync(stagedPath, stagedCorefile, cancellationToken);

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _executable,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            process.StartInfo.ArgumentList.Add("-conf");
            process.StartInfo.ArgumentList.Add(stagedPath);

            try
            {
                try
                {
                    if (!process.Start())
                        throw new InvalidOperationException("CoreDNS validation process could not be started.");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new InvalidOperationException(
                        $"CoreDNS validation could not start. Ensure '{_executable}' is installed in the web container.", ex);
                }

                var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
                var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
                var ready = false;
                using var http = new HttpClient(new HttpClientHandler { UseProxy = false })
                {
                    Timeout = TimeSpan.FromMilliseconds(300)
                };
                while (DateTimeOffset.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
                {
                    if (process.HasExited)
                        break;

                    try
                    {
                        using var response = await http.GetAsync(
                            $"http://127.0.0.1:{readyPort}/ready", cancellationToken);
                        if (response.IsSuccessStatusCode)
                        {
                            ready = true;
                            break;
                        }
                    }
                    catch (HttpRequestException) { }
                    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested) { }

                    await Task.Delay(100, cancellationToken);
                }

                if (!ready)
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        await process.WaitForExitAsync(CancellationToken.None);
                    }
                    var stdout = await stdoutTask;
                    var stderr = await stderrTask;
                    throw new InvalidOperationException(
                        $"CoreDNS rejected the staged configuration or did not become ready. stdout: {stdout}; stderr: {stderr}");
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None);
                }
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
