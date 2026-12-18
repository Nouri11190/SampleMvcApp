using System.Net;
using System.Net.Sockets;

namespace SampleMvcApp.Services;

public sealed class DomainDnsVerifier(IConfiguration configuration)
{
    public const string DefaultRenderIpv4 = "216.24.57.1";
    private readonly IPAddress expectedAddress =
        IPAddress.TryParse(configuration["RENDER_APEX_IPV4"], out var configured) &&
        configured.AddressFamily == AddressFamily.InterNetwork
            ? configured
            : IPAddress.Parse(DefaultRenderIpv4);

    public string ExpectedAddress => expectedAddress.ToString();

    public async Task<DomainDnsVerificationResult> VerifyAsync(
        string domain, CancellationToken cancellationToken = default)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(domain, cancellationToken);
            var ipv4Addresses = addresses
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
                .Distinct()
                .ToArray();

            return new DomainDnsVerificationResult(
                ipv4Addresses.Any(address => address.Equals(expectedAddress)),
                ipv4Addresses.Select(address => address.ToString()).ToArray(),
                ExpectedAddress);
        }
        catch (SocketException)
        {
            return new DomainDnsVerificationResult(false, Array.Empty<string>(), ExpectedAddress);
        }
    }
}

public sealed record DomainDnsVerificationResult(
    bool IsVerified,
    IReadOnlyList<string> ResolvedIpv4Addresses,
    string ExpectedIpv4Address);
