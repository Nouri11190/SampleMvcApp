using System.Text;
using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

public interface IDnsZonePublisher
{
    Task<DnsZonePublishResult> PublishAsync(string domain, string zoneFile, CancellationToken cancellationToken = default);
}

public sealed record DnsZonePublishResult(
    string Status,
    string? PublishedFile = null,
    string? CorefileStatus = null);

/// <summary>
/// Publishes zone files into a dedicated directory. When DNS_COREFILE_PATH is
/// configured, it also regenerates the CoreDNS auto-zone list from the zone
/// files in that directory. Only files in this dedicated directory are treated
/// as approved/published zones.
/// </summary>
public sealed class FileDnsZonePublisher : IDnsZonePublisher
{
    private static readonly SemaphoreSlim PublishLock = new(1, 1);
    private static readonly Regex LabelPattern = new(
        @"^(?!-)[a-z0-9-]{1,63}(?<!-)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly string? _publishDirectory;
    private readonly string? _corefilePath;
    private readonly CoreDnsCorefileRenderer _corefileRenderer;

    public FileDnsZonePublisher(IConfiguration configuration, CoreDnsCorefileRenderer corefileRenderer)
    {
        _corefileRenderer = corefileRenderer;
        var configuredDirectory = configuration["DNS_ZONE_PUBLISH_DIRECTORY"];
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
            _publishDirectory = Path.GetFullPath(configuredDirectory);

        var configuredCorefile = configuration["DNS_COREFILE_PATH"];
        if (!string.IsNullOrWhiteSpace(configuredCorefile))
            _corefilePath = Path.GetFullPath(configuredCorefile);
    }

    public async Task<DnsZonePublishResult> PublishAsync(
        string domain, string zoneFile, CancellationToken cancellationToken = default)
    {
        if (_publishDirectory is null)
            return new DnsZonePublishResult("disabled", CorefileStatus: "disabled");

        var normalizedDomain = NormalizeDomain(domain);
        ArgumentNullException.ThrowIfNull(zoneFile);

        await PublishLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_publishDirectory);
            var targetPath = Path.GetFullPath(Path.Combine(_publishDirectory, normalizedDomain + ".zone"));
            EnsureChildPath(_publishDirectory, targetPath);

            await WriteAtomicallyAsync(targetPath, zoneFile, cancellationToken);

            if (_corefilePath is null)
                return new DnsZonePublishResult("published", targetPath, "not_configured");

            var approvedZones = Directory.EnumerateFiles(_publishDirectory, "*.zone", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => NormalizeDomain(name!))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            var corefile = _corefileRenderer.Render(approvedZones);
            var corefileDirectory = Path.GetDirectoryName(_corefilePath)
                ?? throw new InvalidOperationException("DNS_COREFILE_PATH must include a directory.");
            Directory.CreateDirectory(corefileDirectory);
            await WriteAtomicallyAsync(_corefilePath, corefile, cancellationToken);

            return new DnsZonePublishResult("published", targetPath, "published");
        }
        finally
        {
            PublishLock.Release();
        }
    }

    private static async Task WriteAtomicallyAsync(
        string targetPath, string content, CancellationToken cancellationToken)
    {
        var temporaryPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                16 * 1024, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                var bytes = Encoding.UTF8.GetBytes(content);
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void EnsureChildPath(string directory, string targetPath)
    {
        var expectedPrefix = directory.EndsWith(Path.DirectorySeparatorChar)
            ? directory
            : directory + Path.DirectorySeparatorChar;
        if (!targetPath.StartsWith(expectedPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("The DNS zone path is outside the configured publish directory.");
    }

    private static string NormalizeDomain(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
            throw new ArgumentException("A valid DNS domain name is required.", nameof(domain));

        var trimmed = domain.Trim();
        var normalized = (trimmed.EndsWith(".", StringComparison.Ordinal) ? trimmed[..^1] : trimmed)
            .ToLowerInvariant();

        if (normalized.Length is 0 or > 253 ||
            !normalized.Split('.').All(label => LabelPattern.IsMatch(label)))
            throw new ArgumentException("A valid DNS domain name is required.", nameof(domain));

        return normalized;
    }
}
