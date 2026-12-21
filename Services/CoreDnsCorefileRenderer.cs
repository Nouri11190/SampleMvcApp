using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

/// <summary>
/// Produces CoreDNS server blocks for the explicitly approved authoritative zones.
/// Customer input is validated and never copied into directives other than normalized DNS zone names.
/// </summary>
public sealed class CoreDnsCorefileRenderer
{
    private static readonly Regex LabelPattern = new(
        @"^(?!-)[a-z0-9-]{1,63}(?<!-)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public string Render(IEnumerable<string> approvedZones)
    {
        ArgumentNullException.ThrowIfNull(approvedZones);

        var zones = approvedZones.Select(NormalizeAndValidate).ToArray();
        if (zones.Distinct(StringComparer.Ordinal).Count() != zones.Length)
            throw new ArgumentException("The approved zone list contains duplicates.", nameof(approvedZones));

        var orderedZones = zones.OrderBy(zone => zone, StringComparer.Ordinal).ToArray();
        if (orderedZones.Length == 0)
            return ".:53 {\n    errors\n    log\n    health :8080\n    ready :8181\n}\n";

        var lines = new List<string>();
        for (var index = 0; index < orderedZones.Length; index++)
        {
            var zone = orderedZones[index];
            lines.Add($"{zone}:53 {{");
            lines.Add("    errors");
            lines.Add("    log");
            lines.Add("    reload 30s");
            // The server block itself scopes this file plugin to exactly one authoritative zone.
            lines.Add($"    file /etc/coredns/zones/{zone}.zone");
            if (index == 0)
            {
                lines.Add("    health :8080");
                lines.Add("    ready :8181");
            }
            lines.Add("}");
        }

        return string.Join("\n", lines) + "\n";
    }

    private static string NormalizeAndValidate(string zone)
    {
        if (string.IsNullOrWhiteSpace(zone))
            throw new ArgumentException("Every authoritative zone must be a valid DNS domain name.", nameof(zone));

        var trimmed = zone.Trim();
        var normalized = (trimmed.EndsWith(".", StringComparison.Ordinal) ? trimmed[..^1] : trimmed).ToLowerInvariant();
        if (normalized.Length is 0 or > 253 ||
            !normalized.Split('.').All(label => LabelPattern.IsMatch(label)))
            throw new ArgumentException($"Invalid authoritative DNS zone: '{zone}'.", nameof(zone));

        return normalized;
    }
}
