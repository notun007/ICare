namespace ICare.Application.Branches;

public sealed record BranchInfo(string BranchId, string BranchName);
public sealed record BranchListResult(IReadOnlyList<BranchInfo> Items, bool IsSampleData = false);
