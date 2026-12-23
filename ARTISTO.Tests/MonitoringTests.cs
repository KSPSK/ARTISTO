using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
    private const string TestToken = "test-scrape-token";

    [Fact]
    public async Task Metrics_are_disabled_by_default()
    {
        await using var app = new MonitoringApp();
        using var client = app.Client();
        using var response = await client.GetAsync("/metrics");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Metrics_stay_disabled_when_enabled_without_a_token()
    {
        await using var app = new MonitoringApp(enabled: true, token: "");
        using var client = app.Client();
        using var response = await Scrape(client);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer wrong-token")]
    [InlineData("Basic " + TestToken)]
    public async Task Metrics_reject_missing_or_invalid_authorization(string? authorization)
    {
        await using var app = new MonitoringApp(enabled: true);
        using var client = app.Client();
        if (authorization is not null)
        {
            client.DefaultRequestHeaders.Authorization = AuthenticationHeaderValue.Parse(authorization);
        }

        using var response = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Admin_cookie_does_not_grant_metrics_access()
    {
        using var app = new SocialApp { MonitoringToken = TestToken };
        await app.Seed();
        using var admin = app.Client();
        await app.RegisterAdmin(admin);

        using var response = await admin.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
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

        using var response = await Scrape(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var metrics = await response.Content.ReadAsStringAsync();

        Assert.Contains("http_server_request_duration_seconds_bucket", metrics);
        Assert.Contains("http_server_request_duration_seconds_sum", metrics);
        Assert.Contains("http_server_request_duration_seconds_count", metrics);
        Assert.Contains("http_response_status_code=\"401\"", metrics);
        Assert.Contains("http_response_status_code=\"500\"", metrics);
        Assert.DoesNotContain("do-not-export", metrics);
        Assert.DoesNotContain(TestToken, metrics);
        Assert.DoesNotContain("/health/live", metrics);
        Assert.DoesNotContain("http_route=\"/health\"", metrics);

        using var secondResponse = await Scrape(client);
        var secondMetrics = await secondResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("http_route=\"/metrics\"", secondMetrics);
        var counts = RequestCounts(metrics);
        var secondCounts = RequestCounts(secondMetrics);
        Assert.Equal(2, counts.Length);
        Assert.All(counts, count => Assert.EndsWith(" 1", count));
        Assert.Equal(counts, secondCounts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Order_counters_track_successful_direct_or_offer_orders_and_completion_only(bool useOffer)
    {
        using var app = new SocialApp { MonitoringToken = TestToken };
        await app.Seed();
        using var seller = app.Client();
        using var buyer = app.Client();
        await app.Register(seller);
        await app.Register(buyer);
        var listingId = await app.Artwork(seller, localPickupAvailable: true);

        await AssertOrderCounters(buyer, 0, 0);
        using var ownOrder = await seller.PostAsJsonAsync("/api/orders", new { artworkListingId = listingId });
        Assert.Equal(HttpStatusCode.BadRequest, ownOrder.StatusCode);
        await AssertOrderCounters(buyer, 0, 0);

        int orderId;
        if (useOffer)
        {
            var offerId = await CreateOffer(buyer, listingId);
            await AssertOrderCounters(buyer, 0, 0);
            using var accepted = await seller.PostAsync($"/api/offers/{offerId}/accept", null);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
            orderId = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();
            using var repeated = await seller.PostAsync($"/api/offers/{offerId}/accept", null);
            Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
        }
        else
        {
            using var placed = await buyer.PostAsJsonAsync("/api/orders", new { artworkListingId = listingId });
            Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
            orderId = (await placed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        }

        using var duplicate = await buyer.PostAsJsonAsync("/api/orders", new { artworkListingId = listingId });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var premature = await buyer.PostAsync($"/api/orders/{orderId}/complete", null);
        Assert.Equal(HttpStatusCode.BadRequest, premature.StatusCode);
        await AssertOrderCounters(buyer, 1, 0);

        using var handover = await seller.PostAsync($"/api/orders/{orderId}/handover", null);
        Assert.Equal(HttpStatusCode.OK, handover.StatusCode);
        await AssertOrderCounters(buyer, 1, 0);

        using var completed = await buyer.PostAsync($"/api/orders/{orderId}/complete", null);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        using var repeatedCompletion = await buyer.PostAsync($"/api/orders/{orderId}/complete", null);
        Assert.Equal(HttpStatusCode.BadRequest, repeatedCompletion.StatusCode);
        await AssertOrderCounters(buyer, 1, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rolled_back_orders_do_not_increment_placement_counter(bool useOffer)
    {
        var interceptor = new FailCommitInterceptor();
        using var app = new SocialApp { MonitoringToken = TestToken, Interceptors = [interceptor] };
        await app.Seed();
        using var seller = app.Client();
        using var buyer = app.Client();
        await app.Register(seller);
        await app.Register(buyer);
        var listingId = await app.Artwork(seller, localPickupAvailable: true);
        var offerId = useOffer ? await CreateOffer(buyer, listingId) : 0;

        interceptor.FailNextCommit = true;
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var response = useOffer
                ? await seller.PostAsync($"/api/offers/{offerId}/accept", null)
                : await buyer.PostAsJsonAsync("/api/orders", new { artworkListingId = listingId });
        });

        await AssertOrderCounters(buyer, 0, 0);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ArtistoDbContext>();
        Assert.False(await db.Orders.AnyAsync());
        Assert.Equal(ArtworkListingStatus.Available, (await db.ArtworkListings.SingleAsync()).Status);
    }

    private static async Task<int> CreateOffer(HttpClient buyer, int listingId)
    {
        using var offer = await buyer.PostAsJsonAsync("/api/offers", new { artworkListingId = listingId, amount = 6 });
        Assert.Equal(HttpStatusCode.Created, offer.StatusCode);
        return (await offer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<HttpResponseMessage> Scrape(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/metrics");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TestToken);
        return await client.SendAsync(request);
    }

    private static async Task AssertOrderCounters(HttpClient client, long placed, long completed)
    {
        using var response = await Scrape(client);
        response.EnsureSuccessStatusCode();
        var metrics = await response.Content.ReadAsStringAsync();
        AssertCounter(metrics, "artisto_orders_placed_total", placed);
        AssertCounter(metrics, "artisto_orders_completed_total", completed);
    }

    private static void AssertCounter(string metrics, string name, long expected)
    {
        var line = Assert.Single(metrics.Split('\n'), line =>
            line.StartsWith(name + "{", StringComparison.Ordinal) || line.StartsWith(name + " ", StringComparison.Ordinal));
        var separator = line.Contains('}') ? line.LastIndexOf('}') + 1 : line.IndexOf(' ');
        var value = line[separator..].Trim().Split(' ')[0];
        Assert.Equal(expected, long.Parse(value, CultureInfo.InvariantCulture));
    }

    private sealed class FailCommitInterceptor : DbTransactionInterceptor
    {
        public bool FailNextCommit { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (FailNextCommit)
            {
                FailNextCommit = false;
                throw new InvalidOperationException("Simulated transaction commit failure.");
            }

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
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

    private sealed class MonitoringApp(bool enabled = false, string token = TestToken) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            if (enabled)
            {
                builder.UseSetting("Monitoring:Enabled", "true");
            }

            builder.UseSetting("Monitoring:Token", token);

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
