using ICare.Application.Branches;

namespace ICare.Infrastructure.Branches;

public sealed class SampleBranchDirectory : IBranchDirectory
{
    public Task<BranchListResult> GetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new BranchListResult(
            [new("0001", "Sample branch"), new("0002", "Second sample branch")], IsSampleData: true));
    }
}
