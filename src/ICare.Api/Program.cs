using ICare.Application.Branches;
using ICare.Infrastructure.Branches;
using ICare.Application.AuthorizationLogs;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Api.ExceptionHandling;
using ICare.Application.Health;
using ICare.Infrastructure;
using ICare.Application.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GetApiHealth>();
builder.Services.AddScoped<LoginUser>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "ICare.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(20);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
});
var allowProfileLookupLogin = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Login:AllowProfileLookupLogin");
builder.Services.AddAuthorization(options => options.DefaultPolicy = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .RequireAssertion(context => context.User.HasClaim(ClaimTypes.AuthenticationMethod, "password")
        || allowProfileLookupLogin && context.User.HasClaim(ClaimTypes.AuthenticationMethod, "profile-preview"))
    .Build());
builder.Services.AddScoped<GetBranches>();
builder.Services.AddHttpClient<AsmxBranchDirectory>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<GetAuthorizationLogs>();
builder.Services.AddScoped<GetAuthorizationLogFunctions>();
builder.Services.AddInfrastructure(builder.Configuration, allowSampleData: builder.Environment.IsDevelopment(),
    allowDevelopmentLogin: builder.Environment.IsDevelopment());
builder.Services.AddCors(options => options.AddPolicy("AngularDevelopment", policy =>
    policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
        .AllowAnyHeader().AllowAnyMethod()));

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



