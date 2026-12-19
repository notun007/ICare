using ICare.Application.Branches;
using ICare.Infrastructure.Branches;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.AuthorizationLogs;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Infrastructure.AuthorizationLogFunctions;
using ICare.Infrastructure.Persistence.Oracle;
using ICare.Application.Authentication;
using ICare.Infrastructure.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ICare.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool allowSampleData = false,
        bool allowDevelopmentLogin = false)
    {
        var profileLookupLogin = configuration.GetValue<bool>("Login:AllowProfileLookupLogin");
        if (profileLookupLogin && !allowDevelopmentLogin)
            throw new InvalidOperationException("Profile-only login is allowed only in Development.");
        services.AddSingleton(new LoginPolicy(profileLookupLogin));
        services.AddOptions<OracleProcedureOptions>()
            .Bind(configuration.GetSection(OracleProcedureOptions.SectionName))
            .Validate(options => options.CommandTimeoutSeconds is >= 1 and <= 300,
                "Oracle:CommandTimeoutSeconds must be between 1 and 300.")
            .Validate(options => options.MaxRows is >= 1 and <= 100_000,
                "Oracle:MaxRows must be between 1 and 100000.")
            .ValidateOnStart();
        services.AddScoped<IOracleConnectionFactory>(_ => new OracleConnectionFactory(configuration));
        services.AddScoped<OracleProcedureCommandFactory>();
        services.AddScoped<OracleStoredProcedureExecutor>();
        services.AddScoped<IUserLoginRepository, OracleUserLoginRepository>();
        services.AddScoped<IUserPasswordVerifier, UnconfiguredUserPasswordVerifier>();
        var useSampleData = configuration.GetValue<bool>("AuthorizationLogs:UseSampleData");
        if (useSampleData && !allowSampleData)
            throw new InvalidOperationException("Authorization log sample data is allowed only in Development.");
        if (useSampleData)
        {
            services.AddScoped<IAuthorizationLogRepository, SampleAuthorizationLogRepository>();
            services.AddScoped<IAuthorizationLogFunctionRepository, SampleAuthorizationLogFunctionRepository>();
        }
        else
        {
            services.AddScoped<IAuthorizationLogRepository, OracleAuthorizationLogRepository>();
            services.AddScoped<IAuthorizationLogFunctionRepository, OracleAuthorizationLogFunctionRepository>();
        }
        services.AddOptions<BranchDirectoryOptions>()
            .Bind(configuration.GetSection(BranchDirectoryOptions.SectionName))
            .Validate(value => BranchDirectoryOptions.IsValidUrl(value.BaseUrl), "BranchDirectory:BaseUrl must be an absolute HTTP(S) URL without credentials, query or fragment.")
            .Validate(value => value.TimeoutSeconds is >= 1 and <= 120, "BranchDirectory:TimeoutSeconds must be between 1 and 120.")
            .ValidateOnStart();
        var sampleBranches = configuration.GetValue<bool>("BranchDirectory:UseSampleData");
        if (sampleBranches && !allowSampleData)
            throw new InvalidOperationException("Branch sample data is allowed only in Development.");
        if (sampleBranches) services.AddScoped<IBranchDirectory, SampleBranchDirectory>();
        else services.AddScoped<IBranchDirectory>(provider => provider.GetRequiredService<AsmxBranchDirectory>());
        return services;
    }
}



