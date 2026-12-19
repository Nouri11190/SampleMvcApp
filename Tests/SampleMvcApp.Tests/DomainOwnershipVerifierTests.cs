using System.Net;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class DomainOwnershipVerifierTests
{
    [Fact]
    public async Task VerifyAsync_ReturnsTrueWhenExactTxtChallengeExists()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":0,"Answer":[{"type":16,"data":"\"samplemvcapp-verification=abc123\""}]}""")
        });
        var verifier = new DomainOwnershipVerifier(new HttpClient(handler));

        var result = await verifier.VerifyAsync("example.net", "abc123");

        Assert.True(result);
        Assert.Contains("_samplemvcapp-verification.example.net", handler.RequestedUri);
    }

    [Fact]
    public async Task VerifyAsync_RejectsDifferentTxtValue()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":0,"Answer":[{"type":16,"data":"\"samplemvcapp-verification=wrong\""}]}""")
        });
        var verifier = new DomainOwnershipVerifier(new HttpClient(handler));

        Assert.False(await verifier.VerifyAsync("example.net", "expected"));
    }

    [Fact]
    public async Task VerifyAsync_ReturnsFalseWhenNoTxtAnswerExists()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":0,"Answer":[]}""")
        });
        var verifier = new DomainOwnershipVerifier(new HttpClient(handler));

        Assert.False(await verifier.VerifyAsync("example.net", "abc123"));
    }

    [Fact]
    public void GetRecordName_UsesDedicatedSubdomain()
    {
        Assert.Equal("_samplemvcapp-verification@example.net".Replace("@", "."), DomainOwnershipVerifier.GetRecordName("EXAMPLE.NET"));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public string RequestedUri { get; private set; } = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedUri = request.RequestUri?.ToString() ?? "";
            return Task.FromResult(responseFactory(request));
        }
    }
}
