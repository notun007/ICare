using ICare.Application.Exceptions;

namespace ICare.Application.AuthorizationLogs;

public sealed record AuthorizationLogFilter(
    string? BranchId = "0001",
    string UserId = "nazifa.islam",
    string FunctionId = "0633011",
    string LogStatus = "U",
    string VerificationFlag = "1")
{
    public AuthorizationLogFilter NormalizeAndValidate()
    {
        var errors = new Dictionary<string, string[]>();
        var values = new Dictionary<string, string?>
        {
            ["userId"] = UserId, ["functionId"] = FunctionId,
            ["logStatus"] = LogStatus, ["verificationFlag"] = VerificationFlag
        };
        foreach (var (key, value) in values)
        {
            if (string.IsNullOrWhiteSpace(value)) errors[key] = ["A value is required."];
            else if (value.Trim().Length > 128) errors[key] = ["Use at most 128 characters."];
        }
        var branchId = string.IsNullOrWhiteSpace(BranchId) ? null : BranchId.Trim();
        if (branchId is { Length: > 128 }) errors["branchId"] = ["Use at most 128 characters."];
        if (errors.Count > 0) throw new RequestValidationException(errors);
        return this with { BranchId = branchId, UserId = UserId.Trim(), FunctionId = FunctionId.Trim(),
            LogStatus = LogStatus.Trim(), VerificationFlag = VerificationFlag.Trim() };
    }
}
