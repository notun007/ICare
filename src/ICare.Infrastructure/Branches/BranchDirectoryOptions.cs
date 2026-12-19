namespace ICare.Infrastructure.Branches;

public sealed class BranchDirectoryOptions
{
    public const string SectionName = "BranchDirectory";
    public string BaseUrl { get; set; } = "http://dcvtibank/wsBankUltimusSpark.Service/wsEnquiry.asmx";
    public int TimeoutSeconds { get; set; } = 15;
    public bool UseSampleData { get; set; }
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";

    public static bool IsValidUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.UserInfo);
}
