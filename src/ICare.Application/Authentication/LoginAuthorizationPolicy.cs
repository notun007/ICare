using System.Globalization;

namespace ICare.Application.Authentication;

public sealed record LoginAuthorizationPolicy(string? BranchId, string? BankStaffFlag)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(BranchId) && BankStaffFlag is "0" or "1";

    public bool AllowsProfile(string? homeBranchId, int? bankStaffFlag) =>
        AllowsSession(homeBranchId, bankStaffFlag?.ToString(CultureInfo.InvariantCulture));

    public bool AllowsSession(string? homeBranchId, string? bankStaffFlag) => IsConfigured
        && string.Equals(homeBranchId, BranchId, StringComparison.Ordinal)
        && string.Equals(bankStaffFlag, BankStaffFlag, StringComparison.Ordinal);
}
