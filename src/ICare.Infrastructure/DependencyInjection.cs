using ICare.Infrastructure.WelcomeMail;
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
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool allowSampleData = false)
    {
        services.AddOptions<PasswordDecryptionOptions>()
            .Bind(configuration.GetSection(PasswordDecryptionOptions.SectionName));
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
        services.AddScoped<IOracleProcedureExecutor>(provider => provider.GetRequiredService<OracleStoredProcedureExecutor>());
        services.AddScoped<IUserLoginRepository, OracleUserLoginRepository>();
        var useSampleData = configuration.GetValue<bool>("AuthorizationLogs:UseSampleData");
        if (useSampleData && !allowSampleData)
            throw new InvalidOperationException("Authorization log sample data is allowed only in Development.");
        if (useSampleData)
        {
            services.AddScoped<IAuthorizationLogRepository, SampleAuthorizationLogRepository>();
            services.AddScoped<IAuthorizationLogFunctionRepository, SampleAuthorizationLogFunctionRepository>();
            services.AddScoped<IAuthorizationLogAuthorizationRepository, SampleAuthorizationLogAuthorizationRepository>();
        }
        else
        {
            services.AddOptions<WelcomeMailOptions>().Bind(configuration.GetSection("WelcomeMail"));
            services.AddScoped<IActivationRecipientReader, OracleActivationRecipientReader>();
            services.AddScoped<ITokenRegistration, OracleTokenRegistration>();
            services.AddScoped<WelcomeMailer>();
            services.AddScoped<IWelcomeMail>(sp => sp.GetRequiredService<WelcomeMailer>());
            services.AddScoped<IEmailPreview>(sp => sp.GetRequiredService<WelcomeMailer>());
            services.AddScoped<IAuthorizationLogRepository, OracleAuthorizationLogRepository>();
            services.AddScoped<IAuthorizationLogFunctionRepository, OracleAuthorizationLogFunctionRepository>();
            services.AddScoped<IAuthorizationLogAuthorizationRepository, OracleAuthorizationLogAuthorizationRepository>();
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



