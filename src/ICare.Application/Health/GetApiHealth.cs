namespace ICare.Application.Health;

public sealed class GetApiHealth(TimeProvider clock)
{
    public ApiHealth Execute() => new("Healthy", "ICare.Api", clock.GetUtcNow());
}
