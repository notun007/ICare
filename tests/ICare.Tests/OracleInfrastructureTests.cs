using System.Data;
using System.Xml.Linq;
using ICare.Application.Health;
using ICare.Infrastructure;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Tests;

public sealed class OracleInfrastructureTests
{
    [Fact]
    public void Procedure_command_binds_typed_parameters_by_name_without_opening_connection()
    {
        using var connection = new OracleConnection();
        var factory = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions { CommandTimeoutSeconds = 45 }));
        using var command = factory.Create(connection, "APP.PKG_CUSTOMER.GET_BY_ID", parameters =>
        {
            parameters.Add("p_id", OracleDbType.Int64).Value = 123L;
            parameters.Add("p_filter", OracleDbType.Varchar2, 50).Value = DBNull.Value;
            parameters.Add("p_message", OracleDbType.Varchar2, 200).Direction = ParameterDirection.Output;
            parameters.Add("p_rows", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
        });
        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.Equal(CommandType.StoredProcedure, command.CommandType);
        Assert.True(command.BindByName);
        Assert.Equal(45, command.CommandTimeout);
        Assert.Equal(123L, command.Parameters["p_id"].Value);
        Assert.Equal(DBNull.Value, command.Parameters["p_filter"].Value);
        Assert.Equal(200, command.Parameters["p_message"].Size);
        Assert.Equal(ParameterDirection.Output, command.Parameters["p_rows"].Direction);
        Assert.Equal(OracleDbType.RefCursor, command.Parameters["p_rows"].OracleDbType);
    }

    [Theory]
    [InlineData("")]
    [InlineData("SELECT * FROM CUSTOMERS")]
    [InlineData("BEGIN PKG.RUN; END;")]
    [InlineData("PKG.RUN;DROP TABLE X")]
    [InlineData("A.B.C.D")]
    [InlineData("PKG.RUN\n")]
    public void Procedure_helper_rejects_sql_and_invalid_identifiers(string name)
    {
        using var connection = new OracleConnection();
        var factory = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()));
        Assert.Throws<ArgumentException>(() => factory.Create(connection, name));
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(301)]
    public void Procedure_command_rejects_unbounded_or_invalid_timeout(int seconds)
    {
        using var connection = new OracleConnection();
        var factory = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions { CommandTimeoutSeconds = seconds }));
        Assert.Throws<InvalidOperationException>(() => factory.Create(connection, "PKG.RUN"));
    }

    [Fact]
    public async Task Precancelled_procedures_do_not_create_or_open_a_connection()
    {
        var connections = new TrackingConnectionFactory();
        var options = Options.Create(new OracleProcedureOptions());
        var executor = new OracleStoredProcedureExecutor(connections, new OracleProcedureCommandFactory(options),
            options, NullLogger<OracleStoredProcedureExecutor>.Instance);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.ExecuteAsync("PKG.RUN", cancellationToken: cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.QueryAsync("PKG.GET", _ => { }, _ => 1, cancellation.Token));
        Assert.Equal(0, connections.Created);
    }

    [Fact]
    public void Factory_preserves_timeout_and_pooling_without_opening_connection()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Oracle"] = "User Id=offline;Data Source=offline;Pooling=false;Connection Timeout=60;"
        }).Build();
        using var connection = new OracleConnectionFactory(configuration).CreateConnection();
        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.Equal(60, connection.ConnectionTimeout);
        Assert.False(new OracleConnectionStringBuilder(connection.ConnectionString).Pooling);
    }

    [Fact]
    public void Invalid_connection_configuration_has_sanitized_error()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Oracle"] = "InvalidPrivateSetting=private-value"
        }).Build();
        var exception = Assert.Throws<InvalidOperationException>(() => new OracleConnectionFactory(configuration).CreateConnection());
        Assert.Equal("The Oracle connection configuration is invalid.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("Oracle:CommandTimeoutSeconds", "0")]
    [InlineData("Oracle:CommandTimeoutSeconds", "301")]
    [InlineData("Oracle:MaxRows", "0")]
    [InlineData("Oracle:MaxRows", "100001")]
    public void Configuration_rejects_invalid_procedure_limits(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();
        using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<OracleProcedureOptions>>().Value);
    }

    [Fact]
    public void Dependency_registration_and_health_do_not_require_database_credentials()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<OracleStoredProcedureExecutor>());
        Assert.Equal("Healthy", new GetApiHealth(TimeProvider.System).Execute().Status);
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IOracleConnectionFactory>().CreateConnection());
    }

    private sealed class TrackingConnectionFactory : IOracleConnectionFactory
    {
        public int Created { get; private set; }
        public OracleConnection CreateConnection()
        {
            Created++;
            throw new InvalidOperationException("A cancelled operation must not acquire a connection.");
        }
    }
}

public sealed class ArchitectureTests
{
    [Fact]
    public void Inner_layers_do_not_reference_infrastructure_web_or_database_packages()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "iCare.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var root = directory!.FullName;
        var domain = XDocument.Load(Path.Combine(root, "src/ICare.Domain/ICare.Domain.csproj"));
        Assert.Empty(domain.Descendants("ProjectReference"));
        Assert.Empty(domain.Descendants("PackageReference"));
        var application = XDocument.Load(Path.Combine(root, "src/ICare.Application/ICare.Application.csproj"));
        Assert.Equal("../ICare.Domain/ICare.Domain.csproj", Assert.Single(application.Descendants("ProjectReference")).Attribute("Include")!.Value);
        Assert.Empty(application.Descendants("PackageReference"));
        var api = XDocument.Load(Path.Combine(root, "src/ICare.Api/ICare.Api.csproj"));
        Assert.DoesNotContain(api.Descendants("PackageReference"), item => item.Attribute("Include")!.Value.Contains("Oracle", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(root, "src/ICare.Api"), "*.cs", SearchOption.AllDirectories),
            file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && File.ReadAllText(file).Contains("using Oracle.ManagedDataAccess"));
    }
}
