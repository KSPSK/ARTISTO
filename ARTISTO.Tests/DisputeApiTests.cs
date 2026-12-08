using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ARTISTO.Tests;

public class DisputeApiTests
{
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<int> PlaceOrder(HttpClient buyer, int listingId)
    {
        var response = await buyer.PostAsJsonAsync("/api/orders", new { artworkListingId = listingId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Json(response)).GetProperty("id").GetInt32();
    }

    private static async Task<int> RegisterAdmin(SocialApp app, HttpClient client)
    {
        var username = $"admin-{Guid.NewGuid():N}";
        const string password = "admin-password";

        var register = await client.PostAsJsonAsync("/api/users/register", new
        {
            username,
            password,
            displayName = "Moderator",
            city = "Vilnius"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var adminId = (await register.Content.ReadFromJsonAsync<UserResponse>())!.Id;

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ArtistoDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == adminId);
            user.IsAdmin = true;
            await db.SaveChangesAsync();
        }

        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await Json(login)).GetProperty("isAdmin").GetBoolean());

        return adminId;
    }

    [Fact]
    public async Task Only_buyer_or_seller_can_report_a_problem_and_not_for_cancelled_orders()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var anonymous = app.Client();
        using var seller = app.Client();
        using var buyer = app.Client();
        using var outsider = app.Client();
        using var admin = app.Client();

        await app.Register(seller);
        await app.Register(buyer);
        await app.Register(outsider);
        await RegisterAdmin(app, admin);

        var listingId = await app.Artwork(seller, localPickupAvailable: true);
        var orderId = await PlaceOrder(buyer, listingId);
        var payload = new { reason = "Artwork frame arrived damaged." };

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"/api/orders/{orderId}/dispute", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostAsJsonAsync($"/api/orders/{orderId}/dispute", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync($"/api/orders/{orderId}/dispute", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "   " })).StatusCode);

        var created = await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", payload);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await Json(created);
        Assert.Equal("Open", body.GetProperty("status").GetString());
        Assert.Equal("Artwork frame arrived damaged.", body.GetProperty("reason").GetString());

        // Seller can open a dispute on another order; cancelled orders are rejected.
        var listing2Id = await app.Artwork(seller, localPickupAvailable: true);
        var order2Id = await PlaceOrder(buyer, listing2Id);
        Assert.Equal(HttpStatusCode.Created, (await seller.PostAsJsonAsync($"/api/orders/{order2Id}/dispute", new { reason = "Buyer did not show up." })).StatusCode);

        var listing3Id = await app.Artwork(seller, localPickupAvailable: true);
        var cancelledOrderId = await PlaceOrder(buyer, listing3Id);
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsJsonAsync($"/api/orders/{cancelledOrderId}/cancel", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync($"/api/orders/{cancelledOrderId}/dispute", payload)).StatusCode);
    }

    [Fact]
    public async Task Repeat_report_for_the_same_order_returns_conflict()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var seller = app.Client();
        using var buyer = app.Client();

        await app.Register(seller);
        await app.Register(buyer);
        var listingId = await app.Artwork(seller, localPickupAvailable: true);
        var orderId = await PlaceOrder(buyer, listingId);

        Assert.Equal(HttpStatusCode.Created, (await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "Item not received." })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "Reporting again." })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await seller.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "Counter report." })).StatusCode);
    }

    [Fact]
    public async Task Only_independent_admin_can_list_and_resolve_disputes_and_participants_see_decision()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var seller = app.Client();
        using var buyer = app.Client();
        using var outsider = app.Client();
        using var admin = app.Client();

        await app.Register(seller);
        await app.Register(buyer);
        await app.Register(outsider);
        var adminId = await RegisterAdmin(app, admin);

        var listingId = await app.Artwork(seller, localPickupAvailable: true);
        var orderId = await PlaceOrder(buyer, listingId);

        var created = await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "Wrong item handed over." });
        var disputeId = (await Json(created)).GetProperty("id").GetInt32();

        // Only admins can list the queue; outsiders cannot view the order dispute.
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.GetAsync("/api/disputes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.GetAsync("/api/disputes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.GetAsync($"/api/orders/{orderId}/dispute")).StatusCode);
        Assert.Equal(1, (await Json(await admin.GetAsync("/api/disputes?status=Open"))).GetArrayLength());

        // Non-admins cannot resolve.
        var resolution = new { resolution = "Seller agreed to replace the artwork." };
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", resolution)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seller.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", resolution)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", resolution)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", new { resolution = "   " })).StatusCode);

        // Admin resolves once; second resolve returns 409 Conflict.
        var resolved = await admin.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", resolution);
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        var resolvedBody = await Json(resolved);
        Assert.Equal("Resolved", resolvedBody.GetProperty("status").GetString());
        Assert.Equal("Seller agreed to replace the artwork.", resolvedBody.GetProperty("resolution").GetString());
        Assert.Equal(adminId, resolvedBody.GetProperty("resolvedByAdminId").GetInt32());

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", resolution)).StatusCode);

        // Both buyer and seller can read the resolution on the order endpoint.
        Assert.Equal("Seller agreed to replace the artwork.", (await Json(await buyer.GetAsync($"/api/orders/{orderId}/dispute"))).GetProperty("resolution").GetString());
        Assert.Equal("Seller agreed to replace the artwork.", (await Json(await seller.GetAsync($"/api/orders/{orderId}/dispute"))).GetProperty("resolution").GetString());
        Assert.Equal(1, (await Json(await admin.GetAsync("/api/disputes?status=Resolved"))).GetArrayLength());
    }

    [Fact]
    public async Task Admin_cannot_resolve_dispute_on_their_own_order()
    {
        using var app = new SocialApp();
        await app.Seed();
        using var sellerAdmin = app.Client();
        using var buyer = app.Client();

        await RegisterAdmin(app, sellerAdmin);
        await app.Register(buyer);

        var listingId = await app.Artwork(sellerAdmin, localPickupAvailable: true);
        var orderId = await PlaceOrder(buyer, listingId);

        var created = await buyer.PostAsJsonAsync($"/api/orders/{orderId}/dispute", new { reason = "Not handed over." });
        var disputeId = (await Json(created)).GetProperty("id").GetInt32();

        var response = await sellerAdmin.PostAsJsonAsync($"/api/disputes/{disputeId}/resolve", new { resolution = "Self resolved." });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
