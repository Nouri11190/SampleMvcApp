using System.Text;
using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

public interface IDnsZonePublisher
{
    Task<DnsZonePublishResult> ReconcileAsync(
        IReadOnlyDictionary<string, string> approvedZones,
        CancellationToken cancellationToken = default);
}

public sealed record DnsZonePublishResult(
    string Status,
    int PublishedZoneCount = 0,
    int WithdrawnZoneCount = 0,
    string? CorefileStatus = null);

/// <summary>
/// Reconciles a dedicated DNS directory to the database-approved zone set.
/// Every reconciliation writes current approved zones, withdraws stale zone
/// files, then atomically replaces the CoreDNS configuration.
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
    private readonly ICoreDnsConfigValidator _corefileValidator;

    public FileDnsZonePublisher(
        IConfiguration configuration,
        CoreDnsCorefileRenderer corefileRenderer,
        ICoreDnsConfigValidator corefileValidator)
    {
        _corefileRenderer = corefileRenderer;
        _corefileValidator = corefileValidator;
        var configuredDirectory = configuration["DNS_ZONE_PUBLISH_DIRECTORY"];
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
            _publishDirectory = Path.GetFullPath(configuredDirectory);

        var configuredCorefile = configuration["DNS_COREFILE_PATH"];
        if (!string.IsNullOrWhiteSpace(configuredCorefile))
            _corefilePath = Path.GetFullPath(configuredCorefile);
    }

    public async Task<DnsZonePublishResult> ReconcileAsync(
        IReadOnlyDictionary<string, string> approvedZones,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approvedZones);
        if (_publishDirectory is null)
            return new DnsZonePublishResult("disabled", CorefileStatus: "disabled");

        var normalized = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in approvedZones)
        {
            var domain = NormalizeDomain(entry.Key);
            if (!normalized.TryAdd(domain, entry.Value ?? throw new ArgumentException("Zone content cannot be null.", nameof(approvedZones))))
                throw new ArgumentException("The approved zone list contains duplicate domains.", nameof(approvedZones));
        }

        // Render and validate before touching active files. A missing CoreDNS binary,
        // parser error, or failed startup must fail closed without changing publication.
        var corefile = _corefilePath is null ? null : _corefileRenderer.Render(normalized.Keys);
        if (corefile is not null)
            await _corefileValidator.ValidateAsync(corefile, normalized, cancellationToken);

        await PublishLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_publishDirectory);
            var existingFiles = Directory.EnumerateFiles(_publishDirectory, "*.zone", SearchOption.TopDirectoryOnly).ToArray();
            var approvedFileNames = normalized.Keys.Select(domain => domain + ".zone").ToHashSet(StringComparer.Ordinal);

            // Write every approved zone first. A failed write leaves the old Corefile intact.
            foreach (var entry in normalized)
            {
                var targetPath = Path.GetFullPath(Path.Combine(_publishDirectory, entry.Key + ".zone"));
                EnsureChildPath(_publishDirectory, targetPath);
                await WriteAtomicallyAsync(targetPath, entry.Value, cancellationToken);
            }

            // Switch CoreDNS to the new approved set before deleting withdrawn zone files.
            if (_corefilePath is not null && corefile is not null)
            {
                var corefileDirectory = Path.GetDirectoryName(_corefilePath)
                    ?? throw new InvalidOperationException("DNS_COREFILE_PATH must include a directory.");
                Directory.CreateDirectory(corefileDirectory);
                await WriteAtomicallyAsync(_corefilePath, corefile, cancellationToken);
            }

            var withdrawn = 0;
            foreach (var existingFile in existingFiles)
            {
                if (approvedFileNames.Contains(Path.GetFileName(existingFile)))
                    continue;

                // Only remove ordinary files directly in this dedicated publisher directory.
                File.Delete(existingFile);
                withdrawn++;
            }

            return new DnsZonePublishResult(
                "published",
                normalized.Count,
                withdrawn,
                _corefilePath is null ? "not_configured" : "published");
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
