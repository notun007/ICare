using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ICare.Infrastructure.Authentication;

public sealed class LegacyPasswordVerifier : IUserPasswordVerifier
{
    private readonly HttpClient client;
    private readonly PasswordDecryptionOptions options;
    private readonly ILogger<LegacyPasswordVerifier> logger;

    public LegacyPasswordVerifier(HttpClient client, IOptions<PasswordDecryptionOptions> options,
        ILogger<LegacyPasswordVerifier> logger)
    {
        this.client = client;
        this.options = options.Value;
        this.logger = logger;
        client.MaxResponseContentBufferSize = 64 * 1024;
    }

    public async Task<bool> VerifyAsync(UserLoginProfile? profile, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (profile is null || string.IsNullOrWhiteSpace(profile.StoredPassword)) return false;
        var plain = await DecryptValueAsync(profile.StoredPassword, cancellationToken);
        return plain is not null && PasswordsMatch(password, plain);
    }

    internal async Task<string?> DecryptValueAsync(string encryptedValue, CancellationToken cancellationToken)
    {
        if (!options.TryGetBaseUri(out var baseUri) || string.IsNullOrWhiteSpace(options.ServiceUserId)
            || string.IsNullOrEmpty(options.ServicePassword) || options.TimeoutSeconds is < 1 or > 120)
        {
            logger.LogWarning("Password decryption service configuration is missing or invalid.");
            throw new LoginUnavailableException();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        try
        {
            var token = await AuthenticateAsync(baseUri!, timeout.Token);
            using var response = await DecryptAsync(baseUri!, token, encryptedValue, timeout.Token);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
                return await ReadResponseAsync(response, timeout.Token);

            // A fresh token can recover an expired or revoked service token once.
            token = await AuthenticateAsync(baseUri!, timeout.Token);
            using var retry = await DecryptAsync(baseUri!, token, encryptedValue, timeout.Token);
            return await ReadResponseAsync(retry, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Password decryption service request timed out.");
            throw new LoginUnavailableException();
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or FormatException or NotSupportedException)
        {
            logger.LogWarning("Password decryption service request failed with type {FailureType}.", exception.GetType().Name);
            throw new LoginUnavailableException();
        }
    }

    private async Task<string> AuthenticateAsync(Uri baseUri, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync(new Uri(baseUri, "api/auth/login"),
            new { userId = options.ServiceUserId, password = options.ServicePassword }, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken);
        if (result is null || string.IsNullOrWhiteSpace(result.AccessToken)
            || !string.Equals(result.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            || result.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            logger.LogWarning("Password decryption service returned an invalid or expired token.");
            throw new LoginUnavailableException();
        }
        return result.AccessToken;
    }

    private async Task<HttpResponseMessage> DecryptAsync(Uri baseUri, string token, string encryptedPassword,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "api/transform/decrypt"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { encryptedText = encryptedPassword });
        return await client.SendAsync(request, cancellationToken);
    }

    private static async Task<string?> ReadResponseAsync(HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<DecryptResponse>(cancellationToken: cancellationToken);
        return result?.PlainText;
    }

    private static bool PasswordsMatch(string enteredPassword, string decryptedPassword)
    {
        var enteredBytes = Encoding.UTF8.GetBytes(enteredPassword);
        var decryptedBytes = Encoding.UTF8.GetBytes(decryptedPassword);
        Span<byte> enteredHash = stackalloc byte[32];
        Span<byte> decryptedHash = stackalloc byte[32];
        try
        {
            SHA256.HashData(enteredBytes, enteredHash);
            SHA256.HashData(decryptedBytes, decryptedHash);
            return CryptographicOperations.FixedTimeEquals(enteredHash, decryptedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(enteredBytes);
            CryptographicOperations.ZeroMemory(decryptedBytes);
            CryptographicOperations.ZeroMemory(enteredHash);
            CryptographicOperations.ZeroMemory(decryptedHash);
        }
    }

    private sealed record TokenResponse(string? AccessToken, string? TokenType, DateTimeOffset ExpiresAtUtc);
    private sealed record DecryptResponse(string? PlainText);
}
