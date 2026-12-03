using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace ARTISTO.Tests;

public sealed class PostgreSqlStartupTests
{
    [PostgreSqlMigrationFact]
    public Task Startup_migrates_empty_database_and_restart_preserves_listing_and_image() =>
        PostgreSqlMigrationTests.WithTestDatabaseAsync(async options =>
        {
            await using var db = new ArtistoDbContext(options);
            var connectionString = db.Database.GetConnectionString()!;
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());

            using var image = new Image<Rgba32>(2, 2, new Rgba32(10, 20, 30, 255));
            using var imageStream = new MemoryStream();
            image.SaveAsPng(imageStream);
            var imageBytes = imageStream.ToArray();
            ArtworkResponse savedListing;
            string[] appliedMigrations;

            // Only application startup creates the schema; this test never calls Migrate/EnsureCreated.
            await using (var firstApp = new PostgreSqlApp(connectionString))
            {
                using var owner = firstApp.Client();
                appliedMigrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
                Assert.NotEmpty(appliedMigrations);
                Assert.Equal(db.Database.GetMigrations().ToArray(), appliedMigrations);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Empty(await db.ArtworkListings.ToListAsync());
                Assert.Empty(await db.ArtworkImages.ToListAsync());

                using var registration = await owner.PostAsJsonAsync("/api/users/register", new
                {
                    username = "startup-test-owner",
                    password = "test-password",
                    displayName = "Startup Artist",
                    city = "Vilnius"
                });
                Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

                using var creation = await owner.PostAsJsonAsync("/api/artworklistings", new
                {
                    title = "Persistent painting",
                    description = "Must survive an application restart",
                    price = 42.50m,
                    creatorName = "Startup Artist",
                    category = "Painting",
                    localPickupAvailable = true
                });
                Assert.Equal(HttpStatusCode.Created, creation.StatusCode);
                var created = (await creation.Content.ReadFromJsonAsync<ArtworkResponse>())!;

                using var upload = new MultipartFormDataContent();
                var file = new ByteArrayContent(imageBytes);
                file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                upload.Add(file, "image", "painting.png");
                using var uploaded = await owner.PostAsync($"/api/artworklistings/{created.Id}/image", upload);
                Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);

                using var visitor = firstApp.Client();
                savedListing = (await visitor.GetFromJsonAsync<ArtworkResponse>($"/api/artworklistings/{created.Id}"))!;
                Assert.NotNull(savedListing);
                Assert.True(savedListing.HasImage);
                Assert.False(string.IsNullOrWhiteSpace(savedListing.ImageUrl));
                await AssertImageAsync(visitor, savedListing.ImageUrl!, imageBytes);
            }

            // A fresh host and fresh HTTP client read the same database after the first host is disposed.
            await using (var secondApp = new PostgreSqlApp(connectionString))
            {
                using var visitor = secondApp.Client();
                var restored = await visitor.GetFromJsonAsync<ArtworkResponse>($"/api/artworklistings/{savedListing.Id}");
                Assert.Equal(savedListing, restored);
                await AssertImageAsync(visitor, savedListing.ImageUrl!, imageBytes);
                Assert.Equal(appliedMigrations, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Equal(1, await db.ArtworkListings.CountAsync());
                var storedImage = await db.ArtworkImages.AsNoTracking().SingleAsync();
                Assert.Equal(savedListing.Id, storedImage.ArtworkListingId);
                Assert.Equal("image/png", storedImage.ContentType);
                Assert.Equal(imageBytes, storedImage.Content);
            }
        });

    private static async Task AssertImageAsync(HttpClient client, string path, byte[] expected)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(expected, await response.Content.ReadAsByteArrayAsync());
    }

    private sealed class PostgreSqlApp(string connectionString) : WebApplicationFactory<Program>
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

        public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}
