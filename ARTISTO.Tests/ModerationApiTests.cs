using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ARTISTO.Services;
using Xunit;

namespace ARTISTO.Tests;

public class ModerationApiTests
{
    [Fact]
    public async Task Only_admins_can_access_the_moderation_endpoints()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
        var id = await app.Register(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/listings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/admin/users/{id}/blocked", true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/admin/listings/1")).StatusCode);
    }

    [Fact]
    public async Task Admin_accounts_cannot_be_blocked()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var first = app.Client();
        using var second = app.Client();
        var self = await app.RegisterAdmin(first);
        var other = await app.RegisterAdmin(second);
        foreach (var id in new[] { self, other })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await first.PutAsJsonAsync($"/api/admin/users/{id}/blocked", true)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await first.PutAsJsonAsync("/api/admin/users/9999/blocked", true)).StatusCode);
    }

    [Fact]
    public async Task Search_and_block_revoke_all_sessions_until_fresh_login()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var admin = app.Client();
        using var member = app.Client();
        using var otherSession = app.Client();
        await app.RegisterAdmin(admin);
        var login = new { username = "artfan", password = "test-password", displayName = "Painter", city = "Vilnius" };
        (await member.PostAsJsonAsync("/api/users/register", login)).EnsureSuccessStatusCode();
        (await otherSession.PostAsJsonAsync("/api/users/login", login)).EnsureSuccessStatusCode();
        var matches = await admin.GetFromJsonAsync<ModerationUser[]>("/api/admin/users?search=PAINT");
        var user = Assert.Single(matches!);
        Assert.Equal("artfan", user.Username);
        var raw = await admin.GetStringAsync("/api/admin/users?search=ArtFan");
        Assert.Contains("Painter", raw);
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        var url = $"/api/admin/users/{user.Id}/blocked";
        (await admin.PutAsJsonAsync(url, true)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.PostAsJsonAsync("/api/users/login", login)).StatusCode);
        (await admin.PutAsJsonAsync(url, false)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherSession.GetAsync("/api/users/me")).StatusCode);
        (await member.PostAsJsonAsync("/api/users/login", login)).EnsureSuccessStatusCode();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removal_hides_listing_but_preserves_the_order(bool asAdmin)
    {
        using var app = new SocialApp();
        await app.Seed();
        using var admin = app.Client();
        using var seller = app.Client();
        using var buyer = app.Client();
        await app.RegisterAdmin(admin);
        var sellerId = await app.Register(seller);
        await app.Register(buyer);
        var id = await app.Artwork(seller, true);
        var order = await buyer.PostAsJsonAsync("/api/orders", new { artworkListingId = id });
        order.EnsureSuccessStatusCode();
        var orderId = (await order.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var url = asAdmin ? $"/api/admin/listings/{id}" : $"/api/artworklistings/{id}";
        var actor = asAdmin ? admin : seller;
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.DeleteAsync($"/api/artworklistings/{id}")).StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<ModerationListing[]>("/api/admin/listings"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await actor.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await actor.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync($"/api/artworklistings/{id}")).StatusCode);
        Assert.Empty((await seller.GetFromJsonAsync<JsonElement[]>($"/api/users/{sellerId}/artworklistings"))!);
        Assert.Empty((await buyer.GetFromJsonAsync<JsonElement[]>("/api/artworklistings"))!);
        Assert.Contains("Test artwork", await buyer.GetStringAsync($"/api/orders/{orderId}"));
    }

    [Fact]
    public async Task Removal_closes_open_offers_and_prevents_new_purchases()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var admin = app.Client();
        using var seller = app.Client();
        using var buyer = app.Client();
        await app.RegisterAdmin(admin);
        await app.Register(seller);
        await app.Register(buyer);
        var id = await app.Artwork(seller, true);
        var payload = new { artworkListingId = id, amount = 5m };
        (await buyer.PostAsJsonAsync("/api/offers", payload)).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/admin/listings/{id}")).EnsureSuccessStatusCode();
        Assert.Contains("Declined", await buyer.GetStringAsync("/api/offers?role=buyer"));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsJsonAsync("/api/orders", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsJsonAsync("/api/offers", payload)).StatusCode);
    }
}
