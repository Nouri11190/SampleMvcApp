using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SampleMvcApp.Services;

/// <summary>
/// Feature-gated client for Stalwart's management JMAP API.
/// Secrets are sent only in HTTPS request headers/bodies and are never logged or persisted here.
/// </summary>
public sealed class StalwartProvisioningClient(HttpClient httpClient, IConfiguration configuration)
{
    private const string CoreCapability = "urn:ietf:params:jmap:core";
    private const string StalwartCapability = "urn:stalwart:jmap";

    public bool IsEnabled => configuration.GetValue<bool>("STALWART_PROVISIONING_ENABLED");

    public async Task<StalwartProvisioningResult> CheckConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (!TryGetConfiguration(out var endpoint, out var token, out var error))
            return StalwartProvisioningResult.Failure(error);
        try
        {
            using var request = CreateRequest(endpoint, token, "x:Domain/query",
                new { filter = new { name = "__samplemvcapp_connection_probe__.invalid" } });
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return StalwartProvisioningResult.Failure($"Stalwart management API returned HTTP {(int)response.StatusCode}.");
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return FindMethodResponse(document.RootElement, "x:Domain/query", out _)
                ? StalwartProvisioningResult.Success("Stalwart management API authentication succeeded.")
                : StalwartProvisioningResult.Failure("Stalwart returned an unexpected JMAP response.");
        }
        catch (HttpRequestException)
        {
            return StalwartProvisioningResult.Failure("Stalwart management API could not be reached. Check the HTTPS URL and network access.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StalwartProvisioningResult.Failure("Stalwart management API request timed out.");
        }
        catch (JsonException)
        {
            return StalwartProvisioningResult.Failure("Stalwart returned an invalid JMAP response.");
        }
    }

    public Task<StalwartProvisioningResult> CreateDomainAsync(string domain, CancellationToken cancellationToken = default) =>
        ExecuteCreateAsync("x:Domain/set", new Dictionary<string, object>
        {
            ["create"] = new Dictionary<string, object>
            {
                ["new1"] = new Dictionary<string, object>
                {
                    ["name"] = domain,
                    ["aliases"] = new Dictionary<string, object>(),
                    ["certificateManagement"] = new Dictionary<string, object> { ["@type"] = "Manual" },
                    ["dnsManagement"] = new Dictionary<string, object> { ["@type"] = "Manual" },
                    ["subAddressing"] = new Dictionary<string, object> { ["@type"] = "Enabled" }
                }
            }
        }, cancellationToken);

    public Task<StalwartProvisioningResult> CreateMailboxAsync(
        string domainId, string localPart, string password, long quotaBytes,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            return Task.FromResult(StalwartProvisioningResult.Failure("Mailbox password must contain at least 12 characters."));
        if (quotaBytes < 1)
            return Task.FromResult(StalwartProvisioningResult.Failure("Mailbox quota must be greater than zero."));

        return ExecuteCreateAsync("x:Account/set", new Dictionary<string, object>
        {
            ["create"] = new Dictionary<string, object>
            {
                ["new1"] = new Dictionary<string, object>
                {
                    ["@type"] = "User",
                    ["name"] = localPart,
                    ["domainId"] = domainId,
                    ["credentials"] = new Dictionary<string, object>
                    {
                        ["0"] = new Dictionary<string, object> { ["@type"] = "Password", ["secret"] = password }
                    },
                    ["aliases"] = new Dictionary<string, object>(),
                    ["memberGroupIds"] = new Dictionary<string, object>(),
                    ["roles"] = new Dictionary<string, object> { ["@type"] = "User" },
                    ["permissions"] = new Dictionary<string, object> { ["@type"] = "Inherit" },
                    ["quotas"] = new Dictionary<string, object> { ["maxDiskQuota"] = quotaBytes },
                    ["encryptionAtRest"] = new Dictionary<string, object> { ["@type"] = "Disabled" }
                }
            }
        }, cancellationToken);
    }

    public Task<StalwartProvisioningResult> ResetMailboxPasswordAsync(
        string accountId, string newPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 12)
            return Task.FromResult(StalwartProvisioningResult.Failure("Mailbox password must contain at least 12 characters."));
        return ExecuteAsync("x:Account/set", new
        {
            update = new Dictionary<string, object>
            {
                [accountId] = new Dictionary<string, object>
                {
                    ["credentials/0/secret"] = newPassword
                }
            }
        }, cancellationToken);
    }

    public Task<StalwartProvisioningResult> DeleteMailboxAsync(string accountId, CancellationToken cancellationToken = default) =>
        ExecuteAsync("x:Account/set", new { destroy = new[] { accountId } }, cancellationToken);

    private Task<StalwartProvisioningResult> ExecuteCreateAsync(string method, object arguments, CancellationToken cancellationToken) =>
        ExecuteAsync(method, arguments, cancellationToken, expectCreatedId: true);

    private async Task<StalwartProvisioningResult> ExecuteAsync(
        string method, object arguments, CancellationToken cancellationToken, bool expectCreatedId = false)
    {
        if (!IsEnabled)
            return StalwartProvisioningResult.Failure("Stalwart provisioning is disabled. Enable it only after a real Stalwart server is deployed.");
        if (!TryGetConfiguration(out var endpoint, out var token, out var error))
            return StalwartProvisioningResult.Failure(error);

        try
        {
            using var request = CreateRequest(endpoint, token, method, arguments);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return StalwartProvisioningResult.Failure($"Stalwart management API returned HTTP {(int)response.StatusCode}.");

            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (!FindMethodResponse(document.RootElement, method, out var methodResult))
                return StalwartProvisioningResult.Failure("Stalwart returned an unexpected JMAP response.");

            if (methodResult.TryGetProperty("notCreated", out var notCreated) && notCreated.TryGetProperty("new1", out var createError))
                return StalwartProvisioningResult.Failure(ReadJmapError(createError));
            if (methodResult.TryGetProperty("notUpdated", out var notUpdated) && notUpdated.EnumerateObject().Any())
                return StalwartProvisioningResult.Failure("Stalwart rejected the account update.");
            if (methodResult.TryGetProperty("notDestroyed", out var notDestroyed) && notDestroyed.EnumerateObject().Any())
                return StalwartProvisioningResult.Failure("Stalwart rejected the account deletion.");

            string? remoteId = null;
            if (expectCreatedId)
            {
                if (!methodResult.TryGetProperty("created", out var created) ||
                    !created.TryGetProperty("new1", out var createdObject) ||
                    !createdObject.TryGetProperty("id", out var idElement) ||
                    string.IsNullOrWhiteSpace(remoteId = idElement.GetString()))
                    return StalwartProvisioningResult.Failure("Stalwart did not confirm creation or return a remote identifier.");
            }
            return StalwartProvisioningResult.Success("Stalwart confirmed the requested operation.", remoteId);
        }
        catch (HttpRequestException)
        {
            return StalwartProvisioningResult.Failure("Stalwart management API could not be reached. Check the HTTPS URL and network access.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StalwartProvisioningResult.Failure("Stalwart management API request timed out.");
        }
        catch (JsonException)
        {
            return StalwartProvisioningResult.Failure("Stalwart returned an invalid JMAP response.");
        }
    }

    private HttpRequestMessage CreateRequest(Uri endpoint, string token, string method, object arguments)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["using"] = new[] { CoreCapability, StalwartCapability },
            ["methodCalls"] = new object[] { new object[] { method, arguments, "samplemvcapp" } }
        });
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }

    private bool TryGetConfiguration(out Uri endpoint, out string token, out string error)
    {
        endpoint = null!;
        token = configuration["STALWART_API_TOKEN"] ?? "";
        var configuredUrl = configuration["STALWART_BASE_URL"];
        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps)
        {
            error = "Configure STALWART_BASE_URL as a valid HTTPS URL before enabling provisioning.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(token))
        {
            error = "STALWART_API_TOKEN is not configured.";
            return false;
        }
        endpoint = new Uri(baseUri, "/jmap/");
        error = "";
        return true;
    }

    private static bool FindMethodResponse(JsonElement root, string method, out JsonElement result)
    {
        result = default;
        if (!root.TryGetProperty("methodResponses", out var responses) || responses.ValueKind != JsonValueKind.Array)
            return false;
        foreach (var response in responses.EnumerateArray())
        {
            if (response.ValueKind == JsonValueKind.Array && response.GetArrayLength() >= 2 &&
                response[0].GetString() == method)
            {
                result = response[1];
                return true;
            }
        }
        return false;
    }

    private static string ReadJmapError(JsonElement error) =>
        error.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String
            ? description.GetString() ?? "Stalwart rejected the request."
            : error.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
                ? $"Stalwart rejected the request ({type.GetString()})."
                : "Stalwart rejected the request.";
}

public sealed record StalwartProvisioningResult(bool Succeeded, string Message, string? RemoteId)
{
    public static StalwartProvisioningResult Success(string message, string? remoteId = null) => new(true, message, remoteId);
    public static StalwartProvisioningResult Failure(string message) => new(false, message, null);
}
