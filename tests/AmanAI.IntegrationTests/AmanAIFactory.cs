using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace AmanAI.IntegrationTests;

/// <summary>
/// Boots the real API against a throwaway PostGIS container. The container is started
/// before the host is built, so the connection string is valid from the first request.
/// </summary>
public class AmanAIFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgis/postgis:17-3.5")
        .WithDatabase("amanai_tests")
        .WithUsername("amanai")
        .WithPassword("amanai_tests")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrations", "false");
        builder.UseSetting("Database:EnsureCreated", "true");
        builder.UseSetting("Seed:Enabled", "true");
        builder.UseSetting("Hangfire:Enabled", "false");
        builder.UseSetting("Jwt:Key", "integration-test-signing-key-0123456789abcdef");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
