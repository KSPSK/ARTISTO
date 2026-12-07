using System.Data.Common;
using System.Net;
using System.Text.Json;
using ARTISTO.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ARTISTO.Tests;

public sealed class HealthCheckTests
{
    [Fact]
    public async Task Health_returns_ok_when_database_is_reachable_and_disables_caching()
    {
        await using var app = new SqliteHealthApp();
        using var client = app.Client();

        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("postgresql").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Health_returns_service_unavailable_when_database_connection_is_lost_and_hides_internal_details()
    {
        await using var app = new SqliteHealthApp();
        using var client = app.Client();

        using var healthyResponse = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthyResponse.StatusCode);

        const string secretMarker = "Password=super-secret-db-password";
        app.SimulateConnectionLoss(secretMarker);

        using var unhealthyResponse = await client.GetAsync("/health");
        var body = await unhealthyResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, unhealthyResponse.StatusCode);
        Assert.Equal("application/json", unhealthyResponse.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(secretMarker, body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
        Assert.Equal("Unhealthy", root.GetProperty("checks").GetProperty("postgresql").GetProperty("status").GetString());
        Assert.Equal("Database is unreachable.", root.GetProperty("checks").GetProperty("postgresql").GetProperty("description").GetString());

        using var liveResponse = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
        using var liveDocument = JsonDocument.Parse(await liveResponse.Content.ReadAsStringAsync());
        var liveRoot = liveDocument.RootElement;
        Assert.Equal("Healthy", liveRoot.GetProperty("status").GetString());
        Assert.Equal("Healthy", liveRoot.GetProperty("checks").GetProperty("application").GetProperty("status").GetString());
        Assert.False(liveRoot.GetProperty("checks").TryGetProperty("postgresql", out _));
    }

    [Fact]
    public async Task Health_recovers_to_ok_when_database_connection_is_restored()
    {
        await using var app = new SqliteHealthApp();
        using var client = app.Client();

        app.SimulateConnectionLoss("Connection lost");
        using var failedResponse = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failedResponse.StatusCode);

        app.RestoreConnection();
        using var recoveredResponse = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, recoveredResponse.StatusCode);

        using var document = JsonDocument.Parse(await recoveredResponse.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", document.RootElement.GetProperty("status").GetString());
    }

    private sealed class SqliteHealthApp : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection;
        private readonly ToggleableFailureInterceptor _interceptor = new();

        public SqliteHealthApp()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
        }

        public void SimulateConnectionLoss(string errorMessage)
        {
            _interceptor.FailureMessage = errorMessage;
        }

        public void RestoreConnection()
        {
            _interceptor.FailureMessage = null;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<DbContextOptions<ArtistoDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ArtistoDbContext>>();
                services.AddDbContext<ArtistoDbContext>(options => options
                    .UseSqlite(_connection)
                    .AddInterceptors(_interceptor));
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

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }
    }

    private sealed class ToggleableFailureInterceptor : DbCommandInterceptor
    {
        public string? FailureMessage { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (FailureMessage is not null)
            {
                throw new InvalidOperationException(FailureMessage);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
