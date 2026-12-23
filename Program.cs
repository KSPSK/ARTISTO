using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Extensions;
using ARTISTO.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<ArtistoDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "ARTISTO.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Events.OnValidatePrincipal = async context =>
        {
            var principal = context.Principal;
            var db = context.HttpContext.RequestServices.GetRequiredService<ArtistoDbContext>();
            var version = principal?.FindFirst("session_version")?.Value ?? "0";
            if (principal is null || !principal.TryGetUserId(out var id)
                || !int.TryParse(version, out var sessionVersion)
                || !await db.Users.AnyAsync(user => user.Id == id && !user.IsBlocked
                    && user.SessionVersion == sessionVersion && user.IsAdmin == principal.IsInRole("Admin"),
                    context.HttpContext.RequestAborted))
            {
                context.RejectPrincipal();
                context.Response.Cookies.Delete(options.Cookie.Name);
            }
        };

        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
var authorization = builder.Services.AddAuthorizationBuilder();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<IArtworkImageService, ArtworkImageService>();

// Register Repositories and Services (SOLID: Dependency Injection)
builder.Services.AddScoped<IArtworkListingRepository, ArtworkListingRepository>();
builder.Services.AddScoped<IArtworkListingService, ArtworkListingService>();

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IUserService, UserService>();

builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IOrderQueries, OrderQueries>();
builder.Services.AddScoped<IOrderPlacementService, OrderPlacementService>();
builder.Services.AddScoped<IOrderLifecycleService, OrderLifecycleService>();
builder.Services.AddSingleton<ArtistoMetrics>();
builder.Services.AddScoped<ISocialRepository, SocialRepository>();
builder.Services.AddScoped<ISocialService, SocialService>();
builder.Services.AddScoped<IReviewRepository, ReviewRepository>();
builder.Services.AddScoped<IReviewService, ReviewService>();
builder.Services.AddScoped<IOfferRepository, OfferRepository>();
builder.Services.AddScoped<IOfferQueries, OfferQueries>();
builder.Services.AddScoped<IOfferCreationService, OfferCreationService>();
builder.Services.AddScoped<IOfferNegotiationService, OfferNegotiationService>();
builder.Services.AddScoped<INotificationInbox, NotificationInbox>();
builder.Services.AddScoped<INotificationService, DatabaseNotificationService>();
builder.Services.AddScoped<IChatRepository, ChatRepository>();
builder.Services.AddScoped<IConversationQueries, ConversationQueries>();
builder.Services.AddScoped<IConversationStarter, ConversationStarter>();
builder.Services.AddScoped<IMessageSender, MessageSender>();
builder.Services.AddScoped<IDisputeRepository, DisputeRepository>();
builder.Services.AddScoped<IDisputeService, DisputeService>();
builder.Services.AddScoped<IModerationService, ModerationService>();

builder.Services.AddHealthChecks()
    .AddCheck(
        "application",
        () => HealthCheckResult.Healthy("Application is running."),
        tags: new[] { "live", "ready" })
    .AddCheck<DatabaseHealthCheck>(
        "postgresql",
        tags: new[] { "ready" });

var metricsToken = builder.Configuration["Monitoring:Token"];
var monitoringEnabled = builder.Configuration.GetValue<bool>("Monitoring:Enabled")
    && !string.IsNullOrWhiteSpace(metricsToken);
if (monitoringEnabled)
{
    var expectedToken = Encoding.UTF8.GetBytes(metricsToken!);
    authorization.AddPolicy("MetricsScrape", policy =>
        policy.RequireAssertion(context =>
            context.Resource is HttpContext http && HasMetricsToken(http.Request, expectedToken)));

    builder.Services.AddOpenTelemetry()
        .WithMetrics(metrics => metrics
            .AddMeter("Microsoft.AspNetCore.Hosting")
            .AddMeter(ArtistoMetrics.MeterName)
            .AddPrometheusExporter(options => options.ScrapeResponseCacheDurationMilliseconds = 0));
}

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ArtistoDbContext>();
    // The application uses PostgreSQL; SQLite test fixtures manage their own schema.
    if (db.Database.IsNpgsql())
    {
        try
        {
            app.Logger.LogInformation("Applying database migrations...");
            await db.Database.MigrateAsync();
            app.Logger.LogInformation("Database migrations completed.");
        }
        catch (Exception exception)
        {
            app.Logger.LogCritical(exception, "Database migration failed. Application startup stopped.");
            throw;
        }
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteJsonResponseAsync
}).AllowAnonymous().DisableHttpMetrics();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live"),
    ResponseWriter = HealthCheckResponseWriter.WriteJsonResponseAsync
}).AllowAnonymous().DisableHttpMetrics();

if (monitoringEnabled)
{
    app.MapPrometheusScrapingEndpoint().RequireAuthorization("MetricsScrape").DisableHttpMetrics();
    // Initialize the counters after the meter provider is configured, so zero is exported immediately.
    _ = app.Services.GetRequiredService<ArtistoMetrics>();
}
else
{
    // Do not let the SPA fallback serve an apparent metrics response.
    app.MapGet("/metrics", () => Results.NotFound()).DisableHttpMetrics();
}

app.MapControllerRoute(
    name: "default",
    pattern: "{controller}/{action=Index}/{id?}");

app.MapFallbackToFile("index.html");

app.Run();

static bool HasMetricsToken(HttpRequest request, byte[] expectedToken)
{
    var headers = request.Headers.Authorization;
    return headers.Count == 1
        && AuthenticationHeaderValue.TryParse(headers[0], out var header)
        && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
        && header.Parameter is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header.Parameter), expectedToken);
}

public partial class Program { }
