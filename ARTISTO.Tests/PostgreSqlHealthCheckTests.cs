using System.Net;
using System.Text.Json;
using ARTISTO.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Xunit;

namespace ARTISTO.Tests;

public sealed class PostgreSqlHealthCheckTests
{
    [PostgreSqlMigrationFact]
    public async Task Health_reports_healthy_when_postgresql_is_reachable_unhealthy_when_connection_drops_and_recovers()
    {
        var adminSettings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(PostgreSqlMigrationFactAttribute.ConnectionVariable))
        {
            Pooling = false
        };

        await using var admin = new NpgsqlConnection(adminSettings.ConnectionString);
        await admin.OpenAsync();

        var databaseName = $"artisto_health_tests_{Guid.NewGuid():N}";
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {databaseName} TEMPLATE template0", admin))
        {
            await create.ExecuteNonQueryAsync();
        }

        var appSettings = new NpgsqlConnectionStringBuilder(adminSettings.ConnectionString)
        {
            Database = databaseName,
            Pooling = true
        };

        try
        {
            await using var app = new PostgreSqlHealthApp(appSettings.ConnectionString);
            using var client = app.Client();

            // 1. Database is reachable: /health and /health/live both report Healthy (200 OK).
            using (var healthyResponse = await client.GetAsync("/health"))
            {
                Assert.Equal(HttpStatusCode.OK, healthyResponse.StatusCode);
                Assert.Equal("application/json", healthyResponse.Content.Headers.ContentType?.MediaType);
                Assert.True(healthyResponse.Headers.CacheControl?.NoStore);

                using var document = JsonDocument.Parse(await healthyResponse.Content.ReadAsStringAsync());
                var root = document.RootElement;
                Assert.Equal("Healthy", root.GetProperty("status").GetString());
                Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
                Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("postgresql").GetProperty("status").GetString());
            }

            // 2. Database connection is severed while the application is running.
            await using (var drop = new NpgsqlCommand($"DROP DATABASE {databaseName} WITH (FORCE)", admin))
            {
                await drop.ExecuteNonQueryAsync();
            }

            using (var unhealthyResponse = await client.GetAsync("/health"))
            {
                var body = await unhealthyResponse.Content.ReadAsStringAsync();

                Assert.Equal(HttpStatusCode.ServiceUnavailable, unhealthyResponse.StatusCode);
                Assert.Equal("application/json", unhealthyResponse.Content.Headers.ContentType?.MediaType);
                Assert.DoesNotContain(databaseName, body, StringComparison.Ordinal);
                Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Host=", body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("3D000", body, StringComparison.OrdinalIgnoreCase);

                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
                Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
                var postgresCheck = root.GetProperty("checks").GetProperty("postgresql");
                Assert.Equal("Unhealthy", postgresCheck.GetProperty("status").GetString());
                Assert.Equal("Database is unreachable.", postgresCheck.GetProperty("description").GetString());
                Assert.False(postgresCheck.TryGetProperty("exception", out _));
            }

            // Liveness endpoint still reports Healthy because the application process is running.
            using (var liveResponse = await client.GetAsync("/health/live"))
            {
                Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
                using var document = JsonDocument.Parse(await liveResponse.Content.ReadAsStringAsync());
                var root = document.RootElement;
                Assert.Equal("Healthy", root.GetProperty("status").GetString());
                Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
                Assert.False(root.GetProperty("checks").TryGetProperty("postgresql", out _));
            }

            // 3. Database becomes reachable again: /health recovers to 200 OK.
            await using (var recreate = new NpgsqlCommand($"CREATE DATABASE {databaseName} TEMPLATE template0", admin))
            {
                await recreate.ExecuteNonQueryAsync();
            }

            using (var recoveredResponse = await client.GetAsync("/health"))
            {
                Assert.Equal(HttpStatusCode.OK, recoveredResponse.StatusCode);
                using var document = JsonDocument.Parse(await recoveredResponse.Content.ReadAsStringAsync());
                var root = document.RootElement;
                Assert.Equal("Healthy", root.GetProperty("status").GetString());
                Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("postgresql").GetProperty("status").GetString());
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand($"DROP DATABASE IF EXISTS {databaseName} WITH (FORCE)", admin);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private sealed class PostgreSqlHealthApp(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<DbContextOptions<ArtistoDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ArtistoDbContext>>();
                services.AddDbContext<ArtistoDbContext>(options => options.UseNpgsql(connectionString));
            });
        }

        public HttpClient Client()
        {
            return CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });
        }
    }
}
