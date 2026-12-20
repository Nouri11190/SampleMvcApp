using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace SampleMvcApp.Services;

public interface IDnsParentDelegationLookup
{
    Task<IReadOnlySet<string>?> QueryNameserversAsync(
        string domain, IReadOnlyList<IPAddress> parentServers, CancellationToken cancellationToken);
}

/// <summary>
/// Queries configured parent-authoritative server IPs directly (RD=0) and reads
/// NS referral records from the authority section. It does not trust recursive
/// resolver caches as proof of parent delegation.
/// </summary>
public sealed class UdpDnsParentDelegationLookup : IDnsParentDelegationLookup
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(4);

    public async Task<IReadOnlySet<string>?> QueryNameserversAsync(
        string domain, IReadOnlyList<IPAddress> parentServers, CancellationToken cancellationToken)
    {
        if (parentServers.Count == 0) return null;
        IReadOnlySet<string>? agreed = null;
        foreach (var server in parentServers)
        {
            var result = await QueryServerAsync(domain, server, cancellationToken);
            if (result is null || result.Count == 0) return null;
            if (agreed is not null && !agreed.SetEquals(result)) return null;
            agreed = result;
        }
        return agreed;
    }

    private static async Task<IReadOnlySet<string>?> QueryServerAsync(
        string domain, IPAddress server, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(QueryTimeout);
        try
        {
            var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
            var query = BuildQuery(domain, id);
            using var udp = new UdpClient(server.AddressFamily);
            udp.Connect(server, 53);
            await udp.SendAsync(query, timeout.Token);
            var response = await udp.ReceiveAsync(timeout.Token);
            return ParseReferral(response.Buffer, id, domain);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        catch (SocketException) { return null; }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static byte[] BuildQuery(string domain, ushort id)
    {
        var labels = domain.TrimEnd('.').Split('.');
        using var stream = new MemoryStream();
        Span<byte> header = stackalloc byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(header, id);
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], 0); // RD=0: ask the parent directly
        BinaryPrimitives.WriteUInt16BigEndian(header[4..], 1);
        stream.Write(header);
        foreach (var label in labels)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(label);
            if (bytes.Length is 0 or > 63) throw new FormatException("Invalid DNS label.");
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes);
        }
        stream.WriteByte(0);
        Span<byte> qtype = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(qtype, 2); // NS
        BinaryPrimitives.WriteUInt16BigEndian(qtype[2..], 1); // IN
        stream.Write(qtype);
        return stream.ToArray();
    }

    private static IReadOnlySet<string>? ParseReferral(byte[] packet, ushort expectedId, string domain)
    {
        if (packet.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(packet) != expectedId) return null;
        var flags = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(2));
        if ((flags & 0x8000) == 0 || (flags & 0x0200) != 0 || (flags & 0x000f) != 0) return null;
        var questions = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(4));
        var answers = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(6));
        var authorities = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(8));
        var offset = 12;
        for (var i = 0; i < questions; i++)
        {
            _ = ReadName(packet, ref offset);
            offset = checked(offset + 4);
        }
        for (var i = 0; i < answers; i++) SkipRecord(packet, ref offset);
        var expectedOwner = domain.TrimEnd('.').ToLowerInvariant();
        var nameservers = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < authorities; i++)
        {
            var owner = ReadName(packet, ref offset);
            EnsureAvailable(packet, offset, 10);
            var type = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset));
            var length = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset + 8));
            offset += 10;
            EnsureAvailable(packet, offset, length);
            if (type == 2 && string.Equals(owner, expectedOwner, StringComparison.Ordinal))
            {
                var rdataOffset = offset;
                var target = ReadName(packet, ref rdataOffset);
                nameservers.Add(target.TrimEnd('.').ToLowerInvariant());
            }
            offset += length;
        }
        return nameservers;
    }

    private static void SkipRecord(byte[] packet, ref int offset)
    {
        _ = ReadName(packet, ref offset);
        EnsureAvailable(packet, offset, 10);
        var length = BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset + 8));
        offset += 10;
        EnsureAvailable(packet, offset, length);
        offset += length;
    }

    private static string ReadName(byte[] packet, ref int offset)
    {
        var labels = new List<string>();
        var cursor = offset;
        var resume = -1;
        var jumps = 0;
        while (true)
        {
            EnsureAvailable(packet, cursor, 1);
            var length = packet[cursor++];
            if (length == 0) break;
            if ((length & 0xc0) == 0xc0)
            {
                EnsureAvailable(packet, cursor, 1);
                var pointer = ((length & 0x3f) << 8) | packet[cursor++];
                if (resume < 0) resume = cursor;
                cursor = pointer;
                if (++jumps > 20) throw new FormatException("DNS compression pointer loop.");
                continue;
            }
            if ((length & 0xc0) != 0 || length > 63) throw new FormatException("Invalid DNS label encoding.");
            EnsureAvailable(packet, cursor, length);
            labels.Add(System.Text.Encoding.ASCII.GetString(packet, cursor, length));
            cursor += length;
        }
        offset = resume >= 0 ? resume : cursor;
        return string.Join('.', labels).ToLowerInvariant();
    }

    private static void EnsureAvailable(byte[] packet, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > packet.Length - count)
            throw new FormatException("Truncated DNS response.");
    }
}

/// <summary>Fail-closed comparison against explicitly configured parent servers and expected NS names.</summary>
public sealed class NameserverDelegationVerifier(
    IConfiguration configuration, IDnsParentDelegationLookup lookup)
{
    public async Task<bool> VerifyAsync(string domain, CancellationToken cancellationToken = default)
    {
        if (!TryNormalizeDomain(domain, out var normalized)) return false;
        var parentIps = ParseIps(configuration["DNS_DELEGATION_PARENT_SERVER_IPS"]);
        var expected = ParseNames(configuration["AUTHORITATIVE_NAMESERVERS"]);
        if (parentIps.Count == 0 || expected.Count == 0) return false;

        var actual = await lookup.QueryNameserversAsync(normalized, parentIps, cancellationToken);
        return actual is not null && expected.SetEquals(actual);
    }

    private static IReadOnlyList<IPAddress> ParseIps(string? value) =>
        (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => IPAddress.TryParse(x, out var ip) ? ip : null)
            .Where(x => x is not null).Cast<IPAddress>().Distinct().ToArray();

    private static IReadOnlySet<string> ParseNames(string? value) =>
        (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.TrimEnd('.').ToLowerInvariant())
            .Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);

    private static bool TryNormalizeDomain(string domain, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(domain)) return false;
        try
        {
            normalized = new System.Globalization.IdnMapping().GetAscii(domain.Trim().TrimEnd('.')).ToLowerInvariant();
            return normalized.Length <= 253 && normalized.Split('.').All(label =>
                label.Length is > 0 and <= 63 &&
                label[0] != '-' && label[^1] != '-' &&
                label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
        }
        catch (ArgumentException) { return false; }
    }
}
