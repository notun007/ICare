using System.Data;
using System.Text.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using ICare.Api.Authentication;
using ICare.Api.Controllers;
using ICare.Application.Branches;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using ICare.Infrastructure;
using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using ICare.Infrastructure.Authentication;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Tests;

public sealed class LoginTests
{
    private static readonly LoginAuthorizationPolicy AllowedBranch = new("0001", "0");
    [Fact]
    public void Procedure_binds_only_user_id_and_the_documented_output_cursor()
    {
        using var connection = new OracleConnection();
        using var command = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()))
            .Create(connection, UserLoginProcedure.Name, parameters => UserLoginProcedure.Bind(parameters, "Case.User"));
        Assert.Equal("is_security.fsp_sms_user_profile_gk", command.CommandText);
        Assert.True(command.BindByName);
        Assert.Equal(2, command.Parameters.Count);
        var user = command.Parameters["puser_id"];
        Assert.Equal(OracleDbType.NVarchar2, user.OracleDbType);
        Assert.Equal(200, user.Size);
        Assert.Equal(ParameterDirection.Input, user.Direction);
        Assert.Equal("Case.User", user.Value);
        var cursor = command.Parameters["presult_set_cur"];
        Assert.Equal(OracleDbType.RefCursor, cursor.OracleDbType);
        Assert.Equal(ParameterDirection.Output, cursor.Direction);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public void Cursor_mapping_keeps_password_server_side_and_handles_null_flags_conservatively()
    {
        using var table = new DataTable();
        foreach (var column in new[] { "USER_ID", "USER_NM", "HOME_BRANCH_ID", "BANK_STAFF_FLAG", "AUTHENTICATION_TYPE_ID", "PASSWORD_STRING", "USER_STATUS_ACTIVE_FLAG", "USER_PROFILE_CLOSED_FLAG", "FORCE_PASSWORD_CHANGED_FLAG", "CUSTOMER_ID", "USER_ADDRESS", "ACC_NO" })
            table.Columns.Add(column, typeof(object));
        table.Rows.Add("Case.User", "বাংলা User", "0001", (short)0, "1", "PRIVATE-STORED-VALUE", 1m, 0m, 0m, "00005", "Test address", "00009");
        table.Rows.Add("Case.User", "User", DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
        table.Rows.Add("Case.User", "User", "0001", (short)1, "1", "PRIVATE-STORED-VALUE", 1m, 0m, 0m);
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());
        var profile = UserLoginProcedure.Map(reader);
        Assert.Equal("0001", profile.HomeBranchId);
        Assert.Equal("00005", profile.CustomerId);
        Assert.Equal("Test address", profile.UserAddress);
        Assert.Equal("00009", profile.AccountNumber);
        Assert.Equal(0, profile.BankStaffFlag);
        Assert.Equal("বাংলা User", profile.UserName);
        Assert.Equal("PRIVATE-STORED-VALUE", profile.StoredPassword);
        Assert.True(profile.IsActive);
        Assert.False(profile.IsClosed);
        Assert.False(profile.RequiresPasswordChange);
        Assert.DoesNotContain("PRIVATE-STORED-VALUE", JsonSerializer.Serialize(profile));
        Assert.True(reader.Read());
        profile = UserLoginProcedure.Map(reader);
        Assert.Null(profile.BankStaffFlag);
        Assert.False(profile.IsActive);
        Assert.True(profile.IsClosed);
        Assert.True(profile.RequiresPasswordChange);
        Assert.True(reader.Read());
        Assert.Equal(1, UserLoginProcedure.Map(reader).BankStaffFlag);
    }

    [Fact]
    public void Missing_cursor_columns_are_sanitized()
    {
        using var table = new DataTable();
        table.Columns.Add("USER_ID"); table.Rows.Add("Case.User");
        using var reader = table.CreateDataReader(); reader.Read();
        var exception = Assert.Throws<DataAccessException>(() => UserLoginProcedure.Map(reader));
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("User", "")]
    [InlineData(" ", "password")]
    public async Task Invalid_requests_do_not_access_Oracle(string userId, string password)
    {
        var repository = new RecordingRepository();
        await Assert.ThrowsAsync<RequestValidationException>(() => new LoginUser(repository, new TestVerifier(), AllowedBranch).ExecuteAsync(userId, password));
        Assert.Null(repository.RequestedUserId);
    }

    [Fact]
    public async Task Oversized_values_do_not_access_Oracle()
    {
        var repository = new RecordingRepository();
        var login = new LoginUser(repository, new TestVerifier(), AllowedBranch);
        await Assert.ThrowsAsync<RequestValidationException>(() => login.ExecuteAsync(new string('u', 201), "password"));
        await Assert.ThrowsAsync<RequestValidationException>(() => login.ExecuteAsync("Case.User", new string('p', 257)));
        Assert.Null(repository.RequestedUserId);
    }

    [Fact]
    public async Task Missing_Oracle_configuration_is_a_sanitized_unavailable_error()
    {
        using var provider = new ServiceCollection().AddLogging()
            .AddInfrastructure(new ConfigurationBuilder().Build()).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var exception = await Assert.ThrowsAsync<DataAccessException>(() => scope.ServiceProvider.GetRequiredService<IUserLoginRepository>()
            .FindAsync("Case.User", default));
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task Required_password_change_does_not_grant_a_session()
    {
        var repository = new RecordingRepository { Profile = new UserLoginProfile
        { UserId = "Case.User", UserName = "Test User", HomeBranchId = "0001", BankStaffFlag = 0, IsActive = true, RequiresPasswordChange = true } };
        await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(repository, new TestVerifier(), AllowedBranch).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Successful_verification_forwards_case_sensitive_id_and_returns_only_safe_fields()
    {
        var repository = new RecordingRepository { Profile = Profile() };
        var verifier = new TestVerifier();
        using var cancellation = new CancellationTokenSource();
        var result = await new LoginUser(repository, verifier, AllowedBranch).ExecuteAsync(" Case.User ", " entered password ", cancellation.Token);
        Assert.Equal("Case.User", repository.RequestedUserId);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Equal(" entered password ", verifier.Password);
        Assert.Equal(new SignedInUser("Case.User", "Test User", "0001", BankStaffFlag: 0), result);
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("Password", json);
        Assert.DoesNotContain("PRIVATE-STORED-VALUE", json);
        Assert.DoesNotContain("BankStaffFlag", json);
    }

    [Theory]
    [InlineData(false, false, true, "Case.User")]
    [InlineData(true, true, true, "Case.User")]
    [InlineData(true, false, false, "Case.User")]
    [InlineData(true, false, true, "case.user")]
    public async Task Inactive_closed_bad_password_and_mismatched_profiles_do_not_log_in(bool active, bool closed, bool passwordValid, string returnedId)
    {
        var repository = new RecordingRepository { Profile = Profile(active, closed, returnedId) };
        Assert.Null(await new LoginUser(repository, new TestVerifier { Accept = passwordValid }, AllowedBranch).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Unknown_user_does_not_log_in()
    {
        Assert.Null(await new LoginUser(new RecordingRepository(), new TestVerifier(), AllowedBranch).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Unconfigured_password_verification_never_grants_login_when_profile_exists()
    {
        using var client = new HttpClient();
        var verifier = new LegacyPasswordVerifier(client, Options.Create(new PasswordDecryptionOptions()),
            NullLogger<LegacyPasswordVerifier>.Instance);
        await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(new RecordingRepository { Profile = Profile() }, verifier, AllowedBranch)
            .ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task User_profile_lookup_alone_never_grants_login()
    {
        var repository = new RecordingRepository { Profile = Profile() };
        var verifier = new TestVerifier { Accept = false };
        Assert.Null(await new LoginUser(repository, verifier, AllowedBranch).ExecuteAsync("Case.User", "not-verified"));
        Assert.Equal("not-verified", verifier.Password);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Inactive_and_closed_profiles_do_not_call_decryption(bool active, bool closed)
    {
        var repository = new RecordingRepository { Profile = Profile(active, closed) };
        var verifier = new TestVerifier();
        Assert.Null(await new LoginUser(repository, verifier, AllowedBranch).ExecuteAsync("Case.User", "password"));
        Assert.Null(verifier.Password);
    }

    [Fact]
    public async Task Cancellation_does_not_acquire_a_connection()
    {
        var repository = new RecordingRepository();
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LoginUser(repository, new TestVerifier(), AllowedBranch)
            .ExecuteAsync("Case.User", "password", cancellation.Token));
        Assert.Null(repository.RequestedUserId);
    }

    [Fact]
    public async Task Controller_issues_a_session_only_after_verification_with_no_password_claim()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var jwt = TestJwtOptions();
        var sessions = new JwtSessionService(cache, jwt, TimeProvider.System);
        var authentication = new RecordingAuthentication();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers["X-ICare-Request"] = "1";
        var profile = new UserLoginProfile
        {
            UserId = "Case.User", UserName = "Test User", HomeBranchId = "0001", BankStaffFlag = 0,
            IsActive = true, CustomerId = "00005", UserAddress = "Test address", AccountNumber = "00009"
        };
        var controller = new AuthController(new LoginUser(new RecordingRepository { Profile = profile }, new TestVerifier(), AllowedBranch),
            new TestBranches(), sessions)
            { ControllerContext = new ControllerContext { HttpContext = context } };
        var response = await controller.Login(new LoginRequest { UserId = "Case.User", Password = "entered password" }, default);
        var token = Assert.IsType<AuthenticatedSessionResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        var handler = new JsonWebTokenHandler { MapInboundClaims = false };
        Assert.True(handler.ReadJsonWebToken(token.AccessToken).IsEncrypted);
        var validation = await handler.ValidateTokenAsync(token.AccessToken, jwt.CreateValidationParameters());
        Assert.True(validation.IsValid, validation.Exception?.Message);
        Assert.True(Assert.IsType<JsonWebToken>(validation.SecurityToken).IsEncrypted);
        Assert.Equal("Test Branch", validation.ClaimsIdentity.FindFirst("home_branch_nm")?.Value);
        Assert.Equal("Case.User", validation.ClaimsIdentity.FindFirst("user_id")?.Value);
        Assert.Equal("Test User", validation.ClaimsIdentity.FindFirst("user_nm")?.Value);
        Assert.Equal("0001", validation.ClaimsIdentity.FindFirst("home_branch_id")?.Value);
        Assert.Equal("0", validation.ClaimsIdentity.FindFirst("bank_staff_flag")?.Value);
        Assert.Equal("00005", validation.ClaimsIdentity.FindFirst("customer_id")?.Value);
        Assert.Equal("Test address", validation.ClaimsIdentity.FindFirst("user_address")?.Value);
        Assert.Equal("00009", validation.ClaimsIdentity.FindFirst("acc_no")?.Value);
        Assert.DoesNotContain("Test address", JsonSerializer.Serialize(token));
        Assert.NotNull(sessions.Find(new ClaimsPrincipal(validation.ClaimsIdentity)));
        sessions.Revoke(authentication.Principal);
        Assert.Null(sessions.Find(new ClaimsPrincipal(validation.ClaimsIdentity)));
        Assert.Equal("Case.User", authentication.Principal?.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("0", authentication.Principal?.FindFirstValue("bank_staff_flag"));
        Assert.DoesNotContain(authentication.Principal!.Claims, claim => claim.Type.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(authentication.Principal.Claims, claim => claim.Value is "entered password" or "PRIVATE-STORED-VALUE");
    }

    [Fact]
    public async Task Controller_rejects_cross_site_form_style_requests_before_profile_lookup()
    {
        var repository = new RecordingRepository();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var controller = new AuthController(new LoginUser(repository, new TestVerifier(), AllowedBranch),
            new TestBranches(), new JwtSessionService(cache, TestJwtOptions(), TimeProvider.System))
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var response = await controller.Login(new LoginRequest { UserId = "Case.User", Password = "password" }, default);
        Assert.IsType<BadRequestResult>(response.Result);
        Assert.Null(repository.RequestedUserId);
    }

    [Theory]
    [InlineData("0002")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Mismatched_or_missing_home_branch_never_calls_password_verification(string? homeBranchId)
    {
        var repository = new RecordingRepository { Profile = Profile(homeBranchId: homeBranchId) };
        var verifier = new TestVerifier();
        Assert.Null(await new LoginUser(repository, verifier, AllowedBranch).ExecuteAsync("Case.User", "password"));
        Assert.Null(verifier.Password);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Matching_branch_proceeds_to_password_verification(bool validPassword)
    {
        var repository = new RecordingRepository { Profile = Profile(homeBranchId: "0042") };
        var verifier = new TestVerifier { Accept = validPassword };
        var result = await new LoginUser(repository, verifier, new LoginAuthorizationPolicy("0042", "0"))
            .ExecuteAsync("Case.User", "password");
        Assert.Equal("password", verifier.Password);
        Assert.Equal(validPassword, result is not null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Missing_configured_branch_fails_closed_before_database_or_password_verification(string? branchId)
    {
        var repository = new RecordingRepository { Profile = Profile() };
        var verifier = new TestVerifier();
        await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(repository, verifier, new LoginAuthorizationPolicy(branchId, "0"))
            .ExecuteAsync("Case.User", "password"));
        Assert.Null(repository.RequestedUserId);
        Assert.Null(verifier.Password);
    }

    [Fact]
    public async Task Controller_rejects_mismatched_branch_without_issuing_session()
    {
        var authentication = new RecordingAuthentication();
        var registrations = new ServiceCollection();
        registrations.AddLogging();
        registrations.AddControllers();
        registrations.AddSingleton<IAuthenticationService>(authentication);
        using var services = registrations.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers["X-ICare-Request"] = "1";
        var verifier = new TestVerifier();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var controller = new AuthController(new LoginUser(new RecordingRepository { Profile = Profile(homeBranchId: "0002") }, verifier, AllowedBranch),
            new TestBranches(), new JwtSessionService(cache, TestJwtOptions(), TimeProvider.System))
            { ControllerContext = new ControllerContext { HttpContext = context } };
        var response = await controller.Login(new LoginRequest { UserId = "Case.User", Password = "password" }, default);
        var failure = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, failure.StatusCode);
        Assert.Null(authentication.Principal);
        Assert.Null(verifier.Password);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(null)]
    public async Task Mismatched_or_null_staff_flag_never_calls_password_verification(int? bankStaffFlag)
    {
        var repository = new RecordingRepository { Profile = Profile(bankStaffFlag: bankStaffFlag) };
        var verifier = new TestVerifier();
        Assert.Null(await new LoginUser(repository, verifier, AllowedBranch).ExecuteAsync("Case.User", "password"));
        Assert.Null(verifier.Password);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("not-a-flag")]
    public async Task Missing_or_invalid_staff_flag_configuration_fails_closed(string? configuredFlag)
    {
        var repository = new RecordingRepository { Profile = Profile() };
        var verifier = new TestVerifier();
        var policy = new LoginAuthorizationPolicy("0001", configuredFlag);
        await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(repository, verifier, policy)
            .ExecuteAsync("Case.User", "password"));
        Assert.Null(repository.RequestedUserId);
        Assert.Null(verifier.Password);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    public async Task Configured_staff_flag_match_permits_password_verification(string allowedFlag, int staffFlag)
    {
        var policy = new LoginAuthorizationPolicy("0001", allowedFlag);
        var repository = new RecordingRepository { Profile = Profile(bankStaffFlag: staffFlag) };
        var verifier = new TestVerifier();
        var result = await new LoginUser(repository, verifier, policy).ExecuteAsync("Case.User", "password");
        Assert.Equal("password", verifier.Password);
        Assert.Equal(staffFlag, result!.BankStaffFlag);
    }

    [Theory]
    [InlineData("0001", "0", true)]
    [InlineData("0002", "0", false)]
    [InlineData("0001", "1", false)]
    [InlineData("0001", null, false)]
    public void Protected_sessions_require_both_matching_claims(string? branch, string? staffFlag, bool permitted)
    {
        Assert.Equal(permitted, AllowedBranch.AllowsSession(branch, staffFlag));
    }

    private static UserLoginProfile Profile(bool active = true, bool closed = false, string userId = "Case.User", string? homeBranchId = "0001", int? bankStaffFlag = 0) => new()
    {
        UserId = userId, UserName = "Test User", HomeBranchId = homeBranchId, BankStaffFlag = bankStaffFlag, IsActive = active, IsClosed = closed,
        StoredPassword = "PRIVATE-STORED-VALUE",
    };

    private static JwtTokenOptions TestJwtOptions() => new()
    {
        SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
    };

    private sealed class TestBranches : IBranchDirectory
    {
        public Task<BranchListResult> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new BranchListResult([new("0001", "0001 - Test Branch")]));
    }

    private sealed class RecordingRepository : IUserLoginRepository
    {
        public UserLoginProfile? Profile { get; init; }
        public string? RequestedUserId { get; private set; }
        public CancellationToken Token { get; private set; }
        public Task<UserLoginProfile?> FindAsync(string userId, CancellationToken cancellationToken)
        { RequestedUserId = userId; Token = cancellationToken; return Task.FromResult(Profile); }
    }

    private sealed class TestVerifier : IUserPasswordVerifier
    {
        public bool Accept { get; init; } = true;
        public string? Password { get; private set; }
        public Task<bool> VerifyAsync(UserLoginProfile? profile, string password, CancellationToken cancellationToken)
        { Password = password; return Task.FromResult(Accept && profile is not null); }
    }

    private sealed class RecordingAuthentication : IAuthenticationService
    {
        public ClaimsPrincipal? Principal { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => Task.FromResult(AuthenticateResult.NoResult());
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { Principal = principal; return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }
}
