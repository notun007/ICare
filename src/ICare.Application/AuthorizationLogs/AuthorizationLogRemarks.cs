using System.Text.RegularExpressions;

namespace ICare.Application.AuthorizationLogs;

internal static partial class AuthorizationLogRemarks
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static string? ExtractUserId(string? remarks) => Extract(remarks, UserIdPattern());

    public static string? ExtractAccountNumber(string? remarks) => Extract(remarks, AccountNumberPattern());

    private static string? Extract(string? remarks, Regex pattern)
    {
        if (string.IsNullOrWhiteSpace(remarks)) return null;
        var match = pattern.Match(remarks);
        return match.Success ? match.Groups["value"].Value : null;
    }

    // Explicitly labeled identifiers only. A remark can contain other unrelated IDs and numbers.
    [GeneratedRegex(@"(?<![\p{L}\p{N}_])user[\s_]*id\b\s*[:=\-]\s*['""\[]?(?<value>[\p{L}\p{N}_](?:[\p{L}\p{N}_.@\-]*[\p{L}\p{N}_])?)(?![\p{L}\p{N}_@\-])", Options)]
    private static partial Regex UserIdPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}_])(?:account|acc(?:ount)?|a\s*/\s*c)[\s_]*(?:number|no|num)\b\.?\s*[:=\-]\s*['""\[]?(?<value>[0-9]+(?:-[0-9]+)*)(?![\p{L}\p{N}_/\-])", Options)]
    private static partial Regex AccountNumberPattern();
}
