using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using ICare.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ICare.Tests;

public sealed class LegacyPasswordVerifierTests
{
    private const string EncryptedPassword = "synthetic-ciphertext";
    private const string DecryptedPassword = " ExactPassword ";

    [Theory]
    [InlineData(" ExactPassword ", true)]
    [InlineData("ExactPassword", false)]
    [InlineData(" exactpassword ", false)]
    public async Task Authenticates_with_service_credentials_and_compares_decrypted_password_exactly(string entered, bool expected)
    {
        using var handler = new RecordingHandler(Token("test-jwt"), Response(HttpStatusCode.OK, new { plainText = DecryptedPassword }));
        using var client = new HttpClient(handler);
        Assert.Equal(expected, await Verifier(client).VerifyAsync(Profile(), entered, default));

        Assert.Collection(handler.Requests,
            login => AssertRequest(login, "/api/auth/login", null, "userId", "service-user", "password", "service-secret"),
            decrypt => AssertRequest(decrypt, "/api/transform/decrypt", "test-jwt", "encryptedText", EncryptedPassword));
    }

    [Fact]
    public async Task Decryption_bad_request_is_invalid_credentials()
    {
        using var handler = new RecordingHandler(Token("test-jwt"), Response(HttpStatusCode.BadRequest, new { title = "Cannot decrypt" }));
        using var client = new HttpClient(handler);
        Assert.False(await Verifier(client).VerifyAsync(Profile(), DecryptedPassword, default));
    }

    [Fact]
    public async Task Unauthorized_decryption_requests_authenticate_once_again_with_a_new_token()
    {
        using var handler = new RecordingHandler(Token("first-token"), Response(HttpStatusCode.Unauthorized),
            Token("fresh-token"), Response(HttpStatusCode.OK, new { plainText = DecryptedPassword }));
        using var client = new HttpClient(handler);
        Assert.True(await Verifier(client).VerifyAsync(Profile(), DecryptedPassword, default));
        Assert.Equal("first-token", handler.Requests[1].Token);
        Assert.Equal("fresh-token", handler.Requests[3].Token);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task Unavailable_decryption_service_fails_closed()
    {
        using var handler = new RecordingHandler(Token("test-jwt"), Response(HttpStatusCode.ServiceUnavailable));
        using var client = new HttpClient(handler);
        var exception = await Assert.ThrowsAsync<LoginUnavailableException>(() =>
            Verifier(client).VerifyAsync(Profile(), DecryptedPassword, default));
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task Invalid_token_response_does_not_call_decryption()
    {
        using var handler = new RecordingHandler(Response(HttpStatusCode.OK, new { accessToken = "token", tokenType = "Bearer", expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1) }));
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<LoginUnavailableException>(() => Verifier(client).VerifyAsync(Profile(), DecryptedPassword, default));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Missing_encrypted_password_does_not_contact_service()
    {
        using var handler = new RecordingHandler();
        using var client = new HttpClient(handler);
        Assert.False(await Verifier(client).VerifyAsync(null, DecryptedPassword, default));
        Assert.False(await Verifier(client).VerifyAsync(new UserLoginProfile { UserId = "u", UserName = "User" }, DecryptedPassword, default));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Plain_http_requires_explicit_configuration()
    {
        using var handler = new RecordingHandler();
        using var client = new HttpClient(handler);
        var options = Configuration();
        options.BaseUrl = "http://legacy.example.test";
        var verifier = new LegacyPasswordVerifier(client, Options.Create(options), NullLogger<LegacyPasswordVerifier>.Instance);
        await Assert.ThrowsAsync<LoginUnavailableException>(() => verifier.VerifyAsync(Profile(), DecryptedPassword, default));
        Assert.Empty(handler.Requests);
    }

    private static LegacyPasswordVerifier Verifier(HttpClient client) => new(client,
        Options.Create(Configuration()), NullLogger<LegacyPasswordVerifier>.Instance);

    private static PasswordDecryptionOptions Configuration() => new()
    {
        BaseUrl = "https://legacy.example.test", ServiceUserId = "service-user", ServicePassword = "service-secret"
    };

    private static UserLoginProfile Profile() => new()
    { UserId = "Case.User", UserName = "Test User", StoredPassword = EncryptedPassword, IsActive = true };

    private static HttpResponseMessage Token(string value) => Response(HttpStatusCode.OK,
        new { accessToken = value, tokenType = "Bearer", expiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10) });

    private static HttpResponseMessage Response(HttpStatusCode status, object? body = null) => new(status)
        { Content = JsonContent.Create(body ?? new { }) };

    private static void AssertRequest(CapturedRequest request, string path, string? token,
        string key, string value, string? secondKey = null, string? secondValue = null)
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(path, request.Path);
        Assert.Equal(token, request.Token);
        if (token is not null) Assert.Equal("Bearer", request.Scheme);
        Assert.Equal(value, request.Json.GetProperty(key).GetString());
        if (secondKey is not null) Assert.Equal(secondValue, request.Json.GetProperty(secondKey).GetString());
        Assert.Equal(secondKey is null ? 1 : 2, request.Json.EnumerateObject().Count());
    }

    private sealed record CapturedRequest(HttpMethod Method, string Path, string? Scheme, string? Token, JsonElement Json);

    private sealed class RecordingHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Requests.Add(new(request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter, document.RootElement.Clone()));
            return responses[Requests.Count - 1];
        }
    }
}
