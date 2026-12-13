using System.Net;
using ARTISTO.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ARTISTO.Tests;

[CollectionDefinition("Monitoring", DisableParallelization = true)]
public sealed class MonitoringCollection;

[Collection("Monitoring")]
public sealed class MonitoringTests
{
    [Fact]
    public async Task Metrics_are_disabled_by_default()
    {
        await using var app = new MonitoringApp();
        using var client = app.Client();
        using var response = await client.GetAsync("/metrics");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Metrics_include_request_duration_and_status_codes_but_not_monitoring_traffic()
    {
        await using var app = new MonitoringApp(enabled: true);
        using var client = app.Client();

        using var unauthorized = await client.GetAsync("/api/orders?secret=do-not-export");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using var error = await client.GetAsync("/test-monitoring-error");
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        using var health = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        using var readiness = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);

        using var response = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var metrics = await response.Content.ReadAsStringAsync();

        Assert.Contains("http_server_request_duration_seconds_bucket", metrics);
        Assert.Contains("http_server_request_duration_seconds_sum", metrics);
        Assert.Contains("http_server_request_duration_seconds_count", metrics);
        Assert.Contains("http_response_status_code=\"401\"", metrics);
        Assert.Contains("http_response_status_code=\"500\"", metrics);
        Assert.DoesNotContain("do-not-export", metrics);
        Assert.DoesNotContain("/health/live", metrics);
        Assert.DoesNotContain("http_route=\"/health\"", metrics);

        using var secondResponse = await client.GetAsync("/metrics");
        var secondMetrics = await secondResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("http_route=\"/metrics\"", secondMetrics);
        var counts = RequestCounts(metrics);
        var secondCounts = RequestCounts(secondMetrics);
        Assert.Equal(2, counts.Length);
        Assert.All(counts, count => Assert.EndsWith(" 1", count));
        Assert.Equal(counts, secondCounts);
    }

    private static string[] RequestCounts(string metrics) => metrics.Split('\n')
        .Where(line => line.StartsWith("http_server_request_duration_seconds_count", StringComparison.Ordinal))
        .Select(line =>
        {
            // Samples may contain a timestamp after the count; compare labels and values only.
            var separator = line.LastIndexOf('}') + 1;
            var value = line[separator..].Trim().Split(' ')[0];
            return $"{line[..separator]} {value}";
        })
        .Order(StringComparer.Ordinal)
        .ToArray();

    private sealed class MonitoringApp(bool enabled = false) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            if (enabled)
            {
                builder.UseSetting("Monitoring:Enabled", "true");
            }

            builder.ConfigureServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<DbContextOptions<ArtistoDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ArtistoDbContext>>();
                services.AddDbContext<ArtistoDbContext>(options => options.UseSqlite("Data Source=:memory:"));
                services.AddSingleton<IStartupFilter, ErrorEndpointFilter>();
            });
        }

        public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }

    private sealed class ErrorEndpointFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            // Return a 500 only in the test host; no failure endpoint is added to ARTISTO.
            app.Use(async (context, following) =>
            {
                if (context.Request.Path == "/test-monitoring-error")
                {
                    context.Response.StatusCode = 500;
                    return;
                }

                await following(context);
            });
            next(app);
        };
    }
}
