using System.Text.Json.Serialization;

namespace ICare.Application.Authentication;

// Kept on the server. Do not return this model from an API endpoint.
public sealed class UserLoginProfile
{
    public required string UserId { get; init; }
    public required string UserName { get; init; }
    public string? HomeBranchId { get; init; }
    [JsonIgnore] public string? CustomerId { get; init; }
    [JsonIgnore] public string? UserAddress { get; init; }
    [JsonIgnore] public string? AccountNumber { get; init; }
    [JsonIgnore]
    public int? BankStaffFlag { get; init; }
    public string? AuthenticationTypeId { get; init; }
    public bool IsActive { get; init; }
    public bool IsClosed { get; init; }
    public bool RequiresPasswordChange { get; init; }
    [JsonIgnore]
    public string? StoredPassword { get; init; }
}

public sealed record SignedInUser(string UserId, string UserName, string? HomeBranchId, bool IsProfilePreview = false,
    [property: JsonIgnore] int? BankStaffFlag = null,
    [property: JsonIgnore] string? CustomerId = null,
    [property: JsonIgnore] string? UserAddress = null,
    [property: JsonIgnore] string? AccountNumber = null);

public interface IUserLoginRepository
{
    Task<UserLoginProfile?> FindAsync(string userId, CancellationToken cancellationToken);
}

public interface IUserPasswordVerifier
{
    Task<bool> VerifyAsync(UserLoginProfile? profile, string password, CancellationToken cancellationToken);
}
