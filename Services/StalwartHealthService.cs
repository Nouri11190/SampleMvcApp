using System.Net;
using Microsoft.AspNetCore.WebUtilities;

namespace SampleMvcApp.Services;

public sealed class StalwartHealthService(HttpClient httpClient, IConfiguration configuration)
{
    public async Task<StalwartHealthResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var configuredUrl = configuration["STALWART_BASE_URL"];
        var apiTokenConfigured = !string.IsNullOrWhiteSpace(configuration["STALWART_API_TOKEN"]);

        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps &&
             !(baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)))
        {
            return new StalwartHealthResult("not_configured", false, apiTokenConfigured, null,
                "Configure STALWART_BASE_URL with an HTTPS server URL.");
        }

        var healthUri = new Uri(baseUri, "/healthz/ready");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));

        try
        {
            using var response = await httpClient.GetAsync(healthUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.IsSuccessStatusCode
                ? new StalwartHealthResult("ready", true, apiTokenConfigured, (int)response.StatusCode,
                    "Stalwart is responding and its data store reports ready.")
                : new StalwartHealthResult("unavailable", true, apiTokenConfigured, (int)response.StatusCode,
                    "Stalwart is reachable but its readiness endpoint did not return success.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new StalwartHealthResult("timeout", true, apiTokenConfigured, null,
                "Stalwart did not answer the readiness check within six seconds.");
        }
        catch (HttpRequestException)
        {
            return new StalwartHealthResult("unreachable", true, apiTokenConfigured, null,
                "The Stalwart host could not be reached. Check its URL, TLS certificate and network access.");
        }
    }
}

public sealed record StalwartHealthResult(
    string Status,
    bool EndpointConfigured,
    bool ApiTokenConfigured,
    int? HttpStatusCode,
    string Message);
