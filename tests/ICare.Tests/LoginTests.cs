using System.Data;
using System.Text.Json;
using System.Security.Claims;
using ICare.Api.Controllers;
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
        foreach (var column in new[] { "USER_ID", "USER_NM", "HOME_BRANCH_ID", "AUTHENTICATION_TYPE_ID", "PASSWORD_STRING", "USER_STATUS_ACTIVE_FLAG", "USER_PROFILE_CLOSED_FLAG", "FORCE_PASSWORD_CHANGED_FLAG" })
            table.Columns.Add(column, typeof(object));
        table.Rows.Add("Case.User", "বাংলা User", "0001", "1", "PRIVATE-STORED-VALUE", 1m, 0m, 0m);
        table.Rows.Add("Case.User", "User", DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());
        var profile = UserLoginProcedure.Map(reader);
        Assert.Equal("0001", profile.HomeBranchId);
        Assert.Equal("বাংলা User", profile.UserName);
        Assert.Equal("PRIVATE-STORED-VALUE", profile.StoredPassword);
        Assert.True(profile.IsActive);
        Assert.False(profile.IsClosed);
        Assert.False(profile.RequiresPasswordChange);
        Assert.DoesNotContain("PRIVATE-STORED-VALUE", JsonSerializer.Serialize(profile));
        Assert.True(reader.Read());
        profile = UserLoginProcedure.Map(reader);
        Assert.False(profile.IsActive);
        Assert.True(profile.IsClosed);
        Assert.True(profile.RequiresPasswordChange);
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
        await Assert.ThrowsAsync<RequestValidationException>(() => new LoginUser(repository, new TestVerifier()).ExecuteAsync(userId, password));
        Assert.Null(repository.RequestedUserId);
    }

    [Fact]
    public async Task Oversized_values_do_not_access_Oracle()
    {
        var repository = new RecordingRepository();
        var login = new LoginUser(repository, new TestVerifier());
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
        { UserId = "Case.User", UserName = "Test User", IsActive = true, RequiresPasswordChange = true } };
        await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(repository, new TestVerifier()).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Successful_verification_forwards_case_sensitive_id_and_returns_only_safe_fields()
    {
        var repository = new RecordingRepository { Profile = Profile() };
        var verifier = new TestVerifier();
        using var cancellation = new CancellationTokenSource();
        var result = await new LoginUser(repository, verifier).ExecuteAsync(" Case.User ", " entered password ", cancellation.Token);
        Assert.Equal("Case.User", repository.RequestedUserId);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Equal(" entered password ", verifier.Password);
        Assert.Equal(new SignedInUser("Case.User", "Test User", "0001"), result);
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("Password", json);
        Assert.DoesNotContain("PRIVATE-STORED-VALUE", json);
    }

    [Theory]
    [InlineData(false, false, true, "Case.User")]
    [InlineData(true, true, true, "Case.User")]
    [InlineData(true, false, false, "Case.User")]
    [InlineData(true, false, true, "case.user")]
    public async Task Inactive_closed_bad_password_and_mismatched_profiles_do_not_log_in(bool active, bool closed, bool passwordValid, string returnedId)
    {
        var repository = new RecordingRepository { Profile = Profile(active, closed, returnedId) };
        Assert.Null(await new LoginUser(repository, new TestVerifier { Accept = passwordValid }).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Unknown_user_does_not_log_in()
    {
        Assert.Null(await new LoginUser(new RecordingRepository(), new TestVerifier()).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Unconfigured_password_verification_never_grants_login_even_when_profile_exists()
    {
        var verifier = new UnconfiguredUserPasswordVerifier(NullLogger<UnconfiguredUserPasswordVerifier>.Instance);
        foreach (var profile in new UserLoginProfile?[] { Profile(), null })
            await Assert.ThrowsAsync<LoginUnavailableException>(() => new LoginUser(new RecordingRepository { Profile = profile }, verifier)
                .ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public async Task Development_profile_login_opens_a_preview_without_invoking_password_verification()
    {
        var repository = new RecordingRepository { Profile = new UserLoginProfile
        { UserId = "Case.User", UserName = "Test User", HomeBranchId = "0001", IsActive = true, RequiresPasswordChange = true } };
        var verifier = new UnconfiguredUserPasswordVerifier(NullLogger<UnconfiguredUserPasswordVerifier>.Instance);
        var user = await new LoginUser(repository, verifier, new LoginPolicy(true)).ExecuteAsync("Case.User", "not-verified");
        Assert.Equal(new SignedInUser("Case.User", "Test User", "0001", IsProfilePreview: true), user);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Development_profile_login_still_rejects_inactive_or_closed_profiles(bool active, bool closed)
    {
        var repository = new RecordingRepository { Profile = Profile(active, closed) };
        Assert.Null(await new LoginUser(repository, new TestVerifier(), new LoginPolicy(true)).ExecuteAsync("Case.User", "password"));
    }

    [Fact]
    public void Profile_login_configuration_is_rejected_outside_development()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Login:AllowProfileLookupLogin"] = "true" }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
        using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration, allowDevelopmentLogin: true).BuildServiceProvider();
        Assert.True(provider.GetRequiredService<LoginPolicy>().AllowProfileLookupLogin);
    }

    [Fact]
    public async Task Cancellation_does_not_acquire_a_connection()
    {
        var repository = new RecordingRepository();
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LoginUser(repository, new TestVerifier())
            .ExecuteAsync("Case.User", "password", cancellation.Token));
        Assert.Null(repository.RequestedUserId);
    }

    [Fact]
    public async Task Controller_issues_a_session_only_after_verification_with_no_password_claim()
    {
        var authentication = new RecordingAuthentication();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers["X-ICare-Request"] = "1";
        var controller = new AuthController(new LoginUser(new RecordingRepository { Profile = Profile() }, new TestVerifier()))
            { ControllerContext = new ControllerContext { HttpContext = context } };
        var response = await controller.Login(new LoginRequest { UserId = "Case.User", Password = "entered password" }, default);
        Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal("Case.User", authentication.Principal?.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.DoesNotContain(authentication.Principal!.Claims, claim => claim.Type.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(authentication.Principal.Claims, claim => claim.Value is "entered password" or "PRIVATE-STORED-VALUE");
    }

    [Fact]
    public async Task Controller_rejects_cross_site_form_style_requests_before_profile_lookup()
    {
        var repository = new RecordingRepository();
        var controller = new AuthController(new LoginUser(repository, new TestVerifier()))
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var response = await controller.Login(new LoginRequest { UserId = "Case.User", Password = "password" }, default);
        Assert.IsType<BadRequestResult>(response.Result);
        Assert.Null(repository.RequestedUserId);
    }

    private static UserLoginProfile Profile(bool active = true, bool closed = false, string userId = "Case.User") => new()
    {
        UserId = userId, UserName = "Test User", HomeBranchId = "0001", IsActive = active, IsClosed = closed,
        StoredPassword = "PRIVATE-STORED-VALUE",
    };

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
