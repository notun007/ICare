using ICare.Application.Branches;
using ICare.Infrastructure.Branches;
using ICare.Application.AuthorizationLogs;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Api.ExceptionHandling;
using ICare.Application.Health;
using ICare.Infrastructure;
using ICare.Application.Authentication;
using ICare.Infrastructure.Authentication;
using ICare.Api.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
var jwtOptions = builder.Configuration.GetSection(JwtTokenOptions.SectionName).Get<JwtTokenOptions>() ?? new JwtTokenOptions();
jwtOptions.Validate();
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<JwtSessionService>();
builder.Services.AddScoped<GetApiHealth>();
builder.Services.AddScoped<LoginUser>();
var loginAuthorizationPolicy = new LoginAuthorizationPolicy(builder.Configuration["Login:branch_id"],
    builder.Configuration["Login:bank_staff_flag"]);
builder.Services.AddSingleton(loginAuthorizationPolicy);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = jwtOptions.CreateValidationParameters();
    options.Events.OnTokenValidated = context =>
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<JwtSessionService>();
        if (context.SecurityToken is not JsonWebToken
            {
                IsEncrypted: true, Alg: SecurityAlgorithms.Aes256KW, Enc: SecurityAlgorithms.Aes256CbcHmacSha512,
                InnerToken.Alg: SecurityAlgorithms.HmacSha256
            } || sessions.Find(context.Principal) is null)
            context.Fail("Invalid session.");
        return Task.CompletedTask;
    };
}).AddCookie(options =>
{
    options.Cookie.Name = "ICare.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(jwtOptions.LifetimeMinutes);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = context =>
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<JwtSessionService>();
        if (sessions.Find(context.Principal) is null) context.RejectPrincipal();
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization(options => options.DefaultPolicy = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .RequireClaim(ClaimTypes.AuthenticationMethod, "password")
    .RequireAssertion(context => loginAuthorizationPolicy.AllowsSession(
        context.User.FindFirstValue("home_branch_id"), context.User.FindFirstValue("bank_staff_flag")))
    .Build());
builder.Services.AddScoped<GetBranches>();
builder.Services.AddHttpClient<AsmxBranchDirectory>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<GetAuthorizationLogs>();
builder.Services.AddScoped<GetAuthorizationLogFunctions>();
builder.Services.AddScoped<AuthorizeAuthorizationLogs>();
builder.Services.AddInfrastructure(builder.Configuration, allowSampleData: builder.Environment.IsDevelopment());
builder.Services.AddHttpClient<LegacyPasswordVerifier>(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    .RedactLoggedHeaders(["Authorization"]);
builder.Services.AddTransient<IUserPasswordVerifier>(sp => sp.GetRequiredService<LegacyPasswordVerifier>());
builder.Services.AddCors(options => options.AddPolicy("AngularDevelopment", policy =>
    policy.WithOrigins("http://localhost:4200", "http://localhost:61419", "http://127.0.0.1:4200")
        .AllowAnyHeader().AllowAnyMethod()));

builder.Services.PostConfigure<ICare.Infrastructure.WelcomeMail.WelcomeMailOptions>(options =>
    {
    if (!builder.Environment.IsDevelopment()) options.SamplePassword = null;
});

var app = builder.Build();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseCors("AngularDevelopment");
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers().RequireAuthorization();
app.MapGet("/", () => Results.Redirect("/api/health")).ExcludeFromDescription();
app.Run();

public partial class Program;



