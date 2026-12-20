using System.Text.RegularExpressions;

namespace SampleMvcApp.Services;

/// <summary>
/// Produces a CoreDNS Corefile for the explicitly approved authoritative zones.
/// Customer input is validated and never copied into directives other than the
/// normalized DNS zone names.
/// </summary>
public sealed class CoreDnsCorefileRenderer
{
    private static readonly Regex LabelPattern = new(
        @"^(?!-)[a-z0-9-]{1,63}(?<!-)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public string Render(IEnumerable<string> approvedZones)
    {
        ArgumentNullException.ThrowIfNull(approvedZones);

        var zones = approvedZones
            .Select(NormalizeAndValidate)
            .ToArray();

        if (zones.Distinct(StringComparer.Ordinal).Count() != zones.Length)
            throw new ArgumentException("The approved zone list contains duplicates.", nameof(approvedZones));

        var orderedZones = zones.OrderBy(zone => zone, StringComparer.Ordinal).ToArray();
        if (orderedZones.Length == 0)
            return "health :8080\nready :8181\n";

        var lines = new[]
        {
            ".:53 {",
            "    errors",
            "    log",
            "    reload 30s",
            $"    auto {string.Join(' ', orderedZones)} {{",
            "        directory /etc/coredns/zones ^(.*)\\\\.zone$ {1}",
            "        reload 30s",
            "    }",
            "}",
            "",
            "health :8080",
            "ready :8181"
        };
        return string.Join("\\n", lines) + "\\n";
