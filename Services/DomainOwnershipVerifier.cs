using System.Net.Http.Headers;
using System.Text.Json;

namespace SampleMvcApp.Services;

/// <summary>Checks a customer-controlled TXT record through Cloudflare's public DNS-over-HTTPS JSON endpoint.</summary>
public sealed class DomainOwnershipVerifier(HttpClient httpClient)
{
    public const string RecordPrefix = "_samplemvcapp-verification";
    public const string ValuePrefix = "samplemvcapp-verification=";
    private static readonly Uri ResolverEndpoint = new("https://cloudflare-dns.com/dns-query");

    public static string GetRecordName(string domain) => $"{RecordPrefix}.{domain.TrimEnd('.').ToLowerInvariant()}";

    public async Task<bool> VerifyAsync(string domain, string challenge, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(challenge)) return false;
        var query = $"{ResolverEndpoint}?name={Uri.EscapeDataString(GetRecordName(domain))}&type=TXT";
        using var request = new HttpRequestMessage(HttpMethod.Get, query);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-json"));
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) return false;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!document.RootElement.TryGetProperty("Answer", out var answers) || answers.ValueKind != JsonValueKind.Array) return false;
        var expected = ValuePrefix + challenge;
        foreach (var answer in answers.EnumerateArray())
        {
            if (!answer.TryGetProperty("type", out var type) || type.GetInt32() != 16 ||
                !answer.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.String) continue;
            var actual = data.GetString()?.Trim().Trim('"');
            if (string.Equals(actual, expected, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
