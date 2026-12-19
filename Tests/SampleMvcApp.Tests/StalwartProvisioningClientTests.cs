using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class StalwartProvisioningClientTests
{
    [Fact]
    public async Task ProvisioningIsDisabledUnlessExplicitlyEnabled()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("No request expected."));
        var client = CreateClient(handler, enabled: false);

        var result = await client.CreateDomainAsync("owned.example");

        Assert.False(result.Succeeded);
        Assert.Contains("disabled", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task CreateDomainUsesJmapAndReturnsConfirmedRemoteId()
    {
        var handler = new StubHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return body.Contains("x:Domain/query", StringComparison.Ordinal)
                ? JsonResponse("""{"methodResponses":[["x:Domain/query",{"ids":[]},"samplemvcapp"]]}""")
                : JsonResponse("""{"methodResponses":[["x:Domain/set",{"created":{"new1":{"id":"domain-123"}}},"samplemvcapp"]]}""");
        });
        var client = CreateClient(handler);

        var result = await client.CreateDomainAsync("owned.example");

        Assert.True(result.Succeeded);
        Assert.Equal("domain-123", result.RemoteId);
        Assert.Equal("https://mail.owned.example/jmap/", handler.RequestUri);
        Assert.Equal("Bearer test-token", handler.Authorization);
        Assert.Contains("\"x:Domain/set\"", handler.Body);
        Assert.Contains("\"name\":\"owned.example\"", handler.Body);
    }

    [Fact]
    public async Task CreateMailboxSendsPasswordOnlyToStalwartAndReturnsConfirmedId()
    {
        const string password = "A-long-test-password-123!";
        var handler = new StubHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return body.Contains("x:Account/query", StringComparison.Ordinal)
                ? JsonResponse("""{"methodResponses":[["x:Account/query",{"ids":[]},"samplemvcapp"]]}""")
                : JsonResponse("""{"methodResponses":[["x:Account/set",{"created":{"new1":{"id":"account-456"}}},"samplemvcapp"]]}""");
        });
        var client = CreateClient(handler);

        var result = await client.CreateMailboxAsync("domain-123", "info", password, 1_073_741_824, "mailbox-reference-1");

        Assert.True(result.Succeeded);
        Assert.Equal("account-456", result.RemoteId);
        Assert.Contains(password, handler.Body);
        Assert.Contains("\"domainId\":\"domain-123\"", handler.Body);
        Assert.Contains("\"name\":\"info\"", handler.Body);
    }

    [Fact]
    public async Task CreateMailboxDoesNotReportSuccessWhenStalwartRejectsIt()
    {
        var handler = new StubHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return body.Contains("x:Account/query", StringComparison.Ordinal)
                ? JsonResponse("""{"methodResponses":[["x:Account/query",{"ids":[]},"samplemvcapp"]]}""")
                : JsonResponse("""{"methodResponses":[["x:Account/set",{"notCreated":{"new1":{"type":"forbidden","description":"Missing permission."}}},"samplemvcapp"]]}""");
        });
        var client = CreateClient(handler);

        var result = await client.CreateMailboxAsync("domain-123", "info", "A-long-test-password-123!", 1024, "mailbox-reference-2");

        Assert.False(result.Succeeded);
        Assert.Contains("Missing permission", result.Message);
        Assert.Null(result.RemoteId);
    }

    [Fact]
    public async Task RetryReusesOnlyTheAccountMarkedForThisMailbox()
    {
        var handler = new StubHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            if (body.Contains("x:Account/query", StringComparison.Ordinal))
                return JsonResponse("""{"methodResponses":[["x:Account/query",{"ids":["account-existing"]},"samplemvcapp"]]}""");
            if (body.Contains("x:Account/get", StringComparison.Ordinal))
                return JsonResponse("""{"methodResponses":[["x:Account/get",{"list":[{"id":"account-existing","description":"SampleMvcApp mailbox stable-ref"}]},"samplemvcapp"]]}""");
            throw new InvalidOperationException("An existing mailbox should not be created again.");
        });
        var client = CreateClient(handler);

        var result = await client.CreateMailboxAsync("domain-123", "info", "A-long-test-password-123!", 1024, "stable-ref");

        Assert.True(result.Succeeded);
        Assert.Equal("account-existing", result.RemoteId);
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task RemoteDeletionRequiresStalwartConfirmation()
    {
        var handler = new StubHandler(_ => JsonResponse("""{"methodResponses":[["x:Account/set",{"destroyed":["account-123"]},"samplemvcapp"]]}"""));
        var client = CreateClient(handler);

        var result = await client.DeleteMailboxAsync("account-123");

        Assert.True(result.Succeeded);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task RejectsNonHttpsServerAddressBeforeSendingCredentials()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("No request expected."));
        var client = CreateClient(handler, baseUrl: "http://mail.owned.example");

        var result = await client.CreateDomainAsync("owned.example");

        Assert.False(result.Succeeded);
        Assert.Contains("HTTPS", result.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    private static StalwartProvisioningClient CreateClient(
        StubHandler handler, bool enabled = true, string baseUrl = "https://mail.owned.example")
    {
        var values = new Dictionary<string, string?>
        {
            ["STALWART_PROVISIONING_ENABLED"] = enabled ? "true" : "false",
            ["STALWART_BASE_URL"] = baseUrl,
            ["STALWART_API_TOKEN"] = "test-token"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new StalwartProvisioningClient(new HttpClient(handler), configuration);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public string RequestUri { get; private set; } = "";
        public string Authorization { get; private set; } = "";
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestUri = request.RequestUri?.ToString() ?? "";
            Authorization = request.Headers.Authorization?.ToString() ?? "";
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return responseFactory(request);
        }
    }
}
