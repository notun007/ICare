namespace ICare.Infrastructure.Authentication;

public sealed class PasswordDecryptionOptions
{
    public const string SectionName = "PasswordDecryption";
    public string BaseUrl { get; set; } = "";
    public string ServiceUserId { get; set; } = "";
    public string ServicePassword { get; set; } = "";
    public bool AllowInsecureHttp { get; set; }
    public int TimeoutSeconds { get; set; } = 30;

    public bool TryGetBaseUri(out Uri? uri) => Uri.TryCreate(BaseUrl, UriKind.Absolute, out uri)
        && (uri.Scheme == Uri.UriSchemeHttps || AllowInsecureHttp && uri.Scheme == Uri.UriSchemeHttp)
        && uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.UserInfo);
}
