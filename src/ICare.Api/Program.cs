using ICare.Application.Branches;
using ICare.Infrastructure.Branches;
using ICare.Application.AuthorizationLogs;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Api.ExceptionHandling;
using ICare.Application.Health;
using ICare.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<GetApiHealth>();
builder.Services.AddScoped<GetBranches>();
builder.Services.AddHttpClient<AsmxBranchDirectory>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<GetAuthorizationLogs>();
builder.Services.AddScoped<GetAuthorizationLogFunctions>();
builder.Services.AddInfrastructure(builder.Configuration, allowSampleData: builder.Environment.IsDevelopment());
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
app.MapControllers();
app.MapGet("/", () => Results.Redirect("/api/health")).ExcludeFromDescription();
app.Run();

public partial class Program;



