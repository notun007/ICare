using System.Text.RegularExpressions;

namespace ICare.Infrastructure.AuthorizationLogs;

// Only fixed labels and numeric codes may leave the Oracle boundary.
public sealed class RoleGrantException(string stage, string code, string reason) : Exception(reason)
{
    public string Stage { get; } = stage;
    public string Code { get; } = code;

    public static RoleGrantException FromOracle(int number, string message)
    {
        var stage = "Role procedure";
        if (number == 20871)
        {
            var match = Regex.Match(message, @"ICARE_GRANT\|([A-Z_]{1,32})\|(-?\d{1,5})\|(NULL|-?\d{1,10})\|");
            if (match.Success)
            {
                stage = match.Groups[1].Value switch
                {
                    "INSERT_ROLE" => "Insert role",
                    "LOOKUP_PROFILE" => "Look up user profile",
                    "WRITE_LOG" => "Write role authorization log",
                    "AUTHORIZE_ROLE" => "Authorize role",
                    "VERIFY_ROLE" => "Verify role",
                    _ => stage
                };
                number = Math.Abs(int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
                if (number == 20872 && match.Groups[3].Value != "NULL")
                    return new(stage, "Decision " + match.Groups[3].Value, "The authorization procedure returned an error.");
            }
        }
        var reason = number switch
        {
            1 => "A duplicate key blocked the grant. Check the existing user and role.",
            1403 => "A required record was not found.",
            1422 => "The lookup returned multiple records.",
            1400 => "A required value was missing.",
            1410 => "The role record reference is invalid.",
            12899 or 6502 => "A value exceeded its allowed size or format.",
            20000 when message.Contains("Maker and checker can not be the same person", StringComparison.OrdinalIgnoreCase)
                => "The maker and checker must be different.",
            20873 => "The inserted role did not reach authorized status.",
            _ => "Role grant failed. Contact support with the queue ID and error code."
        };
        return new(stage, $"ORA-{number:D5}", reason);
    }
}
