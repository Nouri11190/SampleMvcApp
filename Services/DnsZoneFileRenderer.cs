using System.Text;
using System.Text.RegularExpressions;
using SampleMvcApp.Models;

namespace SampleMvcApp.Services;

/// <summary>
/// Renders a reviewable BIND-format zone template. It does not publish or reload a DNS server.
/// </summary>
public static class DnsZoneFileRenderer
{
    public static string Render(string domain, IReadOnlyCollection<DomainDnsRecord> records) =>
        Render(domain, records, ["ns1." + domain.Trim().TrimEnd('.').ToLowerInvariant()]);

    public static string Render(
        string domain,
        IReadOnlyCollection<DomainDnsRecord> records,
        IReadOnlyCollection<string> authoritativeNameservers)
    {
        ArgumentNullException.ThrowIfNull(authoritativeNameservers);
        domain = domain.Trim().TrimEnd('.').ToLowerInvariant();
        if (domain.Length is 0 or > 253 || !domain.Split('.').All(label =>
            label.Length is >= 1 and <= 63 &&
            Regex.IsMatch(label, @"^(?!-)[a-z0-9-]+(?<!-)$", RegexOptions.CultureInvariant)))
            throw new ArgumentException("A valid DNS domain name is required.", nameof(domain));

        var origin = domain + ".";
        var nameservers = authoritativeNameservers
            .Select(NormalizeNameserver)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (nameservers.Length == 0)
            throw new ArgumentException("At least one configured authoritative nameserver is required.", nameof(authoritativeNameservers));
        var primaryNameserver = nameservers[0];
        // Unix seconds remain within the unsigned 32-bit SOA serial range until 2106 and advance much more frequently than an hourly date serial.
        var serial = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var output = new StringBuilder();
        output.AppendLine("$ORIGIN " + origin);
        output.AppendLine("$TTL 3600");
        output.AppendLine();
        output.AppendLine("@ IN SOA " + primaryNameserver + " hostmaster." + origin + " (");
        output.AppendLine("    " + serial + " ; serial");
        output.AppendLine("    7200 ; refresh");
        output.AppendLine("    3600 ; retry");
        output.AppendLine("    1209600 ; expire");
        output.AppendLine("    3600 ; negative cache");
        output.AppendLine(")");
        foreach (var nameserver in nameservers)
            output.AppendLine("@ IN NS " + nameserver);

        foreach (var record in records.OrderBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.Type, StringComparer.Ordinal))
        {
            var owner = record.Name == "@" ? "@" : record.Name + "." + origin;
            var value = record.Type == "TXT" ? QuoteTxt(record.Value) : NormalizeDomainTarget(record.Type, record.Value);
            output.Append(owner).Append(" ").Append(record.TtlSeconds)
                .Append(" IN ").Append(record.Type).Append(" ").AppendLine(value);
        }

        return output.ToString();
    }

    private static string NormalizeDomainTarget(string type, string value)
    {
        if (type is "CNAME" or "NS")
            return EnsureFullyQualified(value);

        if (type == "MX")
        {
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
                return parts[0] + " " + EnsureFullyQualified(parts[1]);
        }

        return value;
    }

    private static string EnsureFullyQualified(string value)
    {
        var target = value.Trim();
        return target.EndsWith(".", StringComparison.Ordinal) ? target : target + ".";
    }

    private static string NormalizeNameserver(string value)
    {
        var normalized = EnsureFullyQualified(value.Trim()).ToLowerInvariant();
        var name = normalized.TrimEnd('.');
        if (name.Length is 0 or > 253 || !name.Split('.').All(label =>
            label.Length is >= 1 and <= 63 &&
            Regex.IsMatch(label, @"^(?!-)[a-z0-9-]+(?<!-)$", RegexOptions.CultureInvariant)))
            throw new ArgumentException("Every authoritative nameserver must be a valid DNS hostname.", nameof(value));
        return normalized;
    }

    private static string QuoteTxt(string value)
    {
        if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
            return value;
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
