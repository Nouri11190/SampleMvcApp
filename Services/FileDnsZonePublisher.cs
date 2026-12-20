using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

public interface IDnsZonePublisher
{
    Task<DnsZonePublishResult> PublishAsync(string domain, string zoneFile, CancellationToken cancellationToken = default);
}

public sealed record DnsZonePublishResult(string Status, string? PublishedFile = null);

/// <summary>
/// Publishes a rendered zone into a directory shared with a separately managed DNS server.
/// Disabled unless DNS_ZONE_PUBLISH_DIRECTORY is explicitly configured.
/// </summary>
public sealed class FileDnsZonePublisher : IDnsZonePublisher
{
    private readonly string? _publishDirectory;

    public FileDnsZonePublisher(IConfiguration configuration)
    {
        var configuredDirectory = configuration["DNS_ZONE_PUBLISH_DIRECTORY"];
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
            _publishDirectory = Path.GetFullPath(configuredDirectory);
    }

    public async Task<DnsZonePublishResult> PublishAsync(
        string domain, string zoneFile, CancellationToken cancellationToken = default)
    {
        if (_publishDirectory is null)
            return new DnsZonePublishResult("disabled");

        var normalizedDomain = domain.Trim().TrimEnd('.').ToLowerInvariant();
        if (normalizedDomain.Length is 0 or > 253 ||
            !normalizedDomain.Split('.').All(label =>
                label.Length is >= 1 and <= 63 &&
                Regex.IsMatch(label, @"^(?!-)[a-z0-9-]+(?<!-)$", RegexOptions.CultureInvariant)))
            throw new ArgumentException("A valid DNS domain name is required.", nameof(domain));

        Directory.CreateDirectory(_publishDirectory);
        var targetPath = Path.GetFullPath(Path.Combine(_publishDirectory, normalizedDomain + ".zone"));
        var expectedPrefix = _publishDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? _publishDirectory
            : _publishDirectory + Path.DirectorySeparatorChar;
        if (!targetPath.StartsWith(expectedPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("The DNS zone path is outside the configured publish directory.");

        var temporaryPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                16 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            await using (var writer = new StreamWriter(stream))
            {
                await writer.WriteAsync(zoneFile.AsMemory(), cancellationToken);
                await writer.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, targetPath, overwrite: true);
            return new DnsZonePublishResult("published", targetPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
