namespace ICare.Application.Health;

public sealed record ApiHealth(string Status, string Service, DateTimeOffset Timestamp);
