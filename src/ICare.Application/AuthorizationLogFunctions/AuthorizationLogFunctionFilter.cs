using ICare.Application.Exceptions;

namespace ICare.Application.AuthorizationLogFunctions;

public sealed record AuthorizationLogFunctionFilter(
    string BranchId = "0001",
    string UserId = "nazifa.islam",
    string VerificationFlag = "1")
{
    public AuthorizationLogFunctionFilter NormalizeAndValidate()
    {
        var errors = new Dictionary<string, string[]>();
        var values = new Dictionary<string, string?>
        {
            ["branchId"] = BranchId, ["userId"] = UserId, ["verificationFlag"] = VerificationFlag
        };
        foreach (var (key, value) in values)
        {
            if (string.IsNullOrWhiteSpace(value)) errors[key] = ["A value is required."];
            else if (value.Trim().Length > 128) errors[key] = ["Use at most 128 characters."];
        }
        if (errors.Count > 0) throw new RequestValidationException(errors);
        return this with
        {
            BranchId = BranchId.Trim(), UserId = UserId.Trim(), VerificationFlag = VerificationFlag.Trim()
        };
    }
}
