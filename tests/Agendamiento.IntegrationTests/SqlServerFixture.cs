using Agendamiento.Application.Abstractions;
using Agendamiento.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

[assembly: CaptureConsole]

namespace Agendamiento.IntegrationTests;

/// <summary>
/// Real SQL Server for the integration tests, migrated once per test run.
/// <list type="bullet">
/// <item>Default: SQL Server 2022 in Docker via Testcontainers.</item>
/// <item>Without Docker: set AGENDAMIENTO_TEST_SQL to a server connection string
/// (for example <c>Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True</c>).
/// A throw-away database is created there and dropped at the end.</item>
/// </list>
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string ExternalServerVariable = "AGENDAMIENTO_TEST_SQL";

    /// <summary>Identity reads its schema version (passkeys = Version3) from the application services, as the web app does.</summary>
    private static readonly ServiceProvider IdentityServices = new ServiceCollection()
        .Configure<IdentityOptions>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
        .BuildServiceProvider();

    private MsSqlContainer? _container;

    public string ConnectionString { get; private set; } = string.Empty;

    public string Mode { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        string serverConnectionString;
        var external = Environment.GetEnvironmentVariable(ExternalServerVariable);
        if (string.IsNullOrWhiteSpace(external))
        {
            _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
            await _container.StartAsync();
            serverConnectionString = _container.GetConnectionString();
            Mode = "Testcontainers (SQL Server 2022)";
        }
        else
        {
            serverConnectionString = external;
            Mode = "External server from " + ExternalServerVariable;
        }

        ConnectionString = new SqlConnectionStringBuilder(serverConnectionString)
        {
            InitialCatalog = $"Agendamiento_Tests_{Guid.NewGuid():N}",
            MaxPoolSize = 200,
        }.ConnectionString;

        await using var db = CreateContext(businessId: 0);
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            return;
        }

        SqlConnection.ClearAllPools();
        var builder = new SqlConnectionStringBuilder(ConnectionString);
        var database = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];";
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A context bound to one business, like a request in the panel.</summary>
    public AppDbContext CreateContext(int businessId, string? userName = null) =>
        new(Options(new TestCurrentUser(userName)), new TestTenant(businessId));

    /// <summary>The factory the application services use, bound to one business and one user.</summary>
    public AppDbContextFactory CreateFactory(int businessId, ICurrentUser? user = null) =>
        new(Options(user ?? new TestCurrentUser(null)), new TestTenant(businessId));

    private DbContextOptions<AppDbContext> Options(ICurrentUser currentUser) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(ConnectionString)
            .UseApplicationServiceProvider(IdentityServices)
            .AddInterceptors(new AppointmentAuditInterceptor(currentUser, TimeProvider.System))
            .Options;

    public sealed class TestTenant(int businessId) : ITenantContext
    {
        public int BusinessId => businessId;

        public TimeZoneInfo TimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");
    }

    public sealed class TestCurrentUser(string? userName, bool isAdmin = false, int? professionalId = null) : ICurrentUser
    {
        public string? UserId => null;

        public string? UserName => userName;

        public bool IsAdmin => isAdmin;

        public int? ProfessionalId => professionalId;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
