namespace ICare.Application.Branches;

public interface IBranchDirectory
{
    Task<BranchListResult> GetAsync(CancellationToken cancellationToken);
}

public sealed class GetBranches(IBranchDirectory directory)
{
    public Task<BranchListResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return directory.GetAsync(cancellationToken);
    }
}
