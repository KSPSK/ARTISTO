using ARTISTO.Data;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ARTISTO.Tests;

public class OfferServicesUnitTests
{
    private const int BuyerId = 1;
    private const int SellerId = 2;
    private const int OtherBuyerId = 3;
    private const int LateBuyerId = 4;
    private const int OutsiderId = 5;
    private const int ListingId = 10;
    private const int OfferId = 20;

    [Fact]
    public async Task CreateOffer_WithMoreThanTwoDecimalPlaces_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { Listing = NewListing() };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 50.125m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenBuyerDoesNotExist_ReturnsUnauthorized()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { BuyerExists = false, Listing = NewListing() };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Unauthorized, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenListingDoesNotExist_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository();
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenListingHasNoSeller_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { Listing = NewListing(sellerId: null) };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CreateOffer_OnOwnListing_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { Listing = NewListing() };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            SellerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenLocalPickupIsDisabled_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { Listing = NewListing(localPickupAvailable: false) };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenListingIsNotAvailable_ReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository { Listing = NewListing(status: ArtworkListingStatus.Reserved) };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenInsertConflictsAndStillEligible_ReturnsDuplicateConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository
        {
            Listing = NewListing(),
            InsertReturnId = null
        };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m, Message = "   " },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.Null(repository.InsertedOffer!.Message);
    }

    [Fact]
    public async Task CreateOffer_WhenInsertFailsBecauseListingBecameUnavailable_ReturnsEligibilityError()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var listing = NewListing();
        var repository = new FakeOfferRepository
        {
            Listing = listing,
            InsertReturnId = null,
            OnTryInsert = () => listing.Status = ArtworkListingStatus.Sold
        };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.Equal("This artwork is no longer available.", result.ErrorMessage);
    }

    [Fact]
    public async Task CreateOffer_WhenListingBecomesUnavailableAfterInsert_DeclinesAndReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository
        {
            Listing = NewListing(),
            InsertReturnId = OfferId,
            DeclineIfUnavailableResult = true
        };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenInsertedOfferCannotBeReloaded_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var repository = new FakeOfferRepository
        {
            Listing = NewListing(),
            InsertReturnId = OfferId,
            Offer = null
        };
        var service = new OfferCreationService(repository, new RecordingNotificationService(), dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task CreateOffer_WhenValid_TrimsMessageAndNotifiesSeller()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var notifications = new RecordingNotificationService();
        var repository = new FakeOfferRepository
        {
            Listing = NewListing(),
            InsertReturnId = OfferId,
            Offer = NewOffer(amount: 80m, message: "Can pick up today")
        };
        var service = new OfferCreationService(repository, notifications, dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m, Message = "  Can pick up today  " },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal("Can pick up today", repository.InsertedOffer!.Message);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(SellerId, notification.UserId);
        Assert.Equal(NotificationType.OfferReceived, notification.Type);
        Assert.Equal("/offers", notification.Link);
    }

    [Fact]
    public async Task CreateOffer_WhenReloadedOfferHasNoSeller_SkipsNotificationAndSucceeds()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var notifications = new RecordingNotificationService();
        var offerWithoutListing = new Offer
        {
            Id = OfferId,
            ArtworkListingId = ListingId,
            BuyerId = BuyerId,
            Amount = 80m,
            Status = OfferStatus.Pending
        };
        var repository = new FakeOfferRepository
        {
            Listing = NewListing(),
            InsertReturnId = OfferId,
            Offer = offerWithoutListing
        };
        var service = new OfferCreationService(repository, notifications, dbScope.Context);

        var result = await service.CreateOfferAsync(
            new CreateOfferRequest { ArtworkListingId = ListingId, Amount = 80m },
            BuyerId,
            CancellationToken.None);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Empty(notifications.Sent);
        Assert.Equal(string.Empty, result.Value!.ArtworkTitle);
        Assert.Equal(0m, result.Value.ListingPrice);
        Assert.Null(result.Value.SellerId);
        Assert.Equal(string.Empty, result.Value.BuyerDisplayName);
        Assert.Equal(string.Empty, result.Value.SellerDisplayName);
    }

    [Fact]
    public async Task AcceptOffer_WhenOfferDoesNotExist_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer: null);

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task AcceptOffer_PendingByBuyer_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));

        var result = await service.AcceptOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task AcceptOffer_PendingWithMissingListing_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Pending);
        offer.ArtworkListing = null;
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer);

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task AcceptOffer_CounteredBySeller_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Countered, counterAmount: 95m));

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task AcceptOffer_WhenAlreadyDeclined_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Declined));

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task AcceptOffer_WhenOrderPlacementFails_PropagatesError()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, orders, notifications) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));
        orders.ResultToReturn = ServiceResult<OrderResponse>.Conflict("Already reserved.");

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
        Assert.Equal("Already reserved.", result.ErrorMessage);
        Assert.Equal(0, repository.SaveCount);
        Assert.Empty(notifications.Sent);
    }

    [Fact]
    public async Task AcceptOffer_PendingBySeller_CreatesOrderDeclinesOtherOffersAndNotifiesParties()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var competingOffer = new Offer { Id = 21, ArtworkListingId = ListingId, BuyerId = OtherBuyerId, Status = OfferStatus.Pending };
        var (service, repository, orders, notifications) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));
        repository.OpenOffers = [competingOffer];
        repository.LateDeclinedBuyerIds = [OtherBuyerId, LateBuyerId];

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OfferStatus.Accepted, result.Value!.Status);
        Assert.Equal(77, result.Value.OrderId);
        Assert.Equal(80m, orders.LastAgreedPrice);
        Assert.Equal(OfferStatus.Declined, competingOffer.Status);
        Assert.Equal(1, repository.SaveCount);
        Assert.Equal(3, notifications.Sent.Count);
        Assert.Contains(notifications.Sent, n => n.UserId == BuyerId && n.Type == NotificationType.OfferAccepted && n.Link == "/orders/77");
        Assert.Contains(notifications.Sent, n => n.UserId == OtherBuyerId && n.Type == NotificationType.OfferDeclined);
        Assert.Contains(notifications.Sent, n => n.UserId == LateBuyerId && n.Type == NotificationType.OfferDeclined);
    }

    [Fact]
    public async Task AcceptOffer_CounteredByBuyer_UsesCounterAmountAndNotifiesSeller()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, orders, notifications) = CreateNegotiation(
            dbScope.Context,
            NewOffer(OfferStatus.Countered, counterAmount: 95m));

        var result = await service.AcceptOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(95m, orders.LastAgreedPrice);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(SellerId, notification.UserId);
        Assert.Equal(NotificationType.OfferAccepted, notification.Type);
    }

    [Fact]
    public async Task AcceptOffer_CounteredByBuyerWhenListingMissing_SkipsSellerNotificationAndNotifiesDeclinedBuyers()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Countered, counterAmount: 95m);
        offer.ArtworkListing = null;
        var (service, repository, _, notifications) = CreateNegotiation(dbScope.Context, offer);
        repository.LateDeclinedBuyerIds = [OtherBuyerId];

        var result = await service.AcceptOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        var declined = Assert.Single(notifications.Sent);
        Assert.Equal(OtherBuyerId, declined.UserId);
        Assert.Equal(NotificationType.OfferDeclined, declined.Type);
    }

    [Fact]
    public async Task AcceptOffer_WhenConcurrencyConflictOccurs_ReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));
        repository.SaveException = new DbUpdateConcurrencyException("Changed concurrently.");

        var result = await service.AcceptOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task DeclineOffer_WhenOfferDoesNotExist_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer: null);

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task DeclineOffer_PendingByBuyer_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));

        var result = await service.DeclineOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task DeclineOffer_CounteredBySeller_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Countered, counterAmount: 95m));

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task DeclineOffer_WhenAlreadyAccepted_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Accepted));

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task DeclineOffer_PendingBySeller_DeclinesAndNotifiesBuyer()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, _, notifications) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OfferStatus.Declined, result.Value!.Status);
        Assert.Equal(1, repository.SaveCount);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(BuyerId, notification.UserId);
        Assert.Equal(NotificationType.OfferDeclined, notification.Type);
    }

    [Fact]
    public async Task DeclineOffer_CounteredByBuyer_DeclinesAndNotifiesSeller()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, notifications) = CreateNegotiation(
            dbScope.Context,
            NewOffer(OfferStatus.Countered, counterAmount: 95m));

        var result = await service.DeclineOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OfferStatus.Declined, result.Value!.Status);
        Assert.Equal(SellerId, Assert.Single(notifications.Sent).UserId);
    }

    [Fact]
    public async Task DeclineOffer_CounteredByBuyerWhenListingMissing_SkipsNotification()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Countered, counterAmount: 95m);
        offer.ArtworkListing = null;
        var (service, _, _, notifications) = CreateNegotiation(dbScope.Context, offer);

        var result = await service.DeclineOfferAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Empty(notifications.Sent);
    }

    [Fact]
    public async Task DeclineOffer_PendingWhenListingMissingTitle_DeclinesAndNotifiesBuyer()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Pending);
        offer.ArtworkListing!.User = null;
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer);

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(string.Empty, result.Value!.SellerDisplayName);
    }

    [Fact]
    public async Task DeclineOffer_WhenConcurrencyConflictOccurs_ReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));
        repository.SaveException = new DbUpdateConcurrencyException("Changed concurrently.");

        var result = await service.DeclineOfferAsync(OfferId, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WhenOfferDoesNotExist_ReturnsNotFound()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer: null);

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 95m }, SellerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WhenListingIsMissing_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Pending);
        offer.ArtworkListing = null;
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer);

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 95m }, SellerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task CounterOffer_ByBuyer_ReturnsForbidden()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending));

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 95m }, BuyerId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WhenNotPending_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Countered, counterAmount: 95m));

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 100m }, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WhenListingIsNoLongerAvailable_ReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var offer = NewOffer(OfferStatus.Pending);
        offer.ArtworkListing!.Status = ArtworkListingStatus.Reserved;
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, offer);

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 95m }, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WithMoreThanTwoDecimalPlaces_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 95.125m }, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CounterOffer_AtOrBelowOriginalAmount_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 80m }, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CounterOffer_AboveListingPrice_ReturnsBadRequest()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 121m }, SellerId);

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
    }

    [Fact]
    public async Task CounterOffer_WithMessage_TrimsMessageAndNotifiesBuyer()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, _, notifications) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));

        var result = await service.CounterOfferAsync(
            OfferId,
            new CounterOfferRequest { Amount = 100m, Message = "  Meet in the middle  " },
            SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OfferStatus.Countered, result.Value!.Status);
        Assert.Equal(100m, result.Value.CounterAmount);
        Assert.Equal("Meet in the middle", result.Value.CounterMessage);
        Assert.Equal(1, repository.SaveCount);
        var notification = Assert.Single(notifications.Sent);
        Assert.Equal(BuyerId, notification.UserId);
        Assert.Equal(NotificationType.OfferCountered, notification.Type);
    }

    [Fact]
    public async Task CounterOffer_WithBlankMessage_StoresNullCounterMessage()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, _, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));

        var result = await service.CounterOfferAsync(
            OfferId,
            new CounterOfferRequest { Amount = 100m, Message = "   " },
            SellerId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Null(result.Value!.CounterMessage);
    }

    [Fact]
    public async Task CounterOffer_WhenConcurrencyConflictOccurs_ReturnsConflict()
    {
        await using var dbScope = await CreateSqliteContextAsync();
        var (service, repository, _, _) = CreateNegotiation(dbScope.Context, NewOffer(OfferStatus.Pending, amount: 80m));
        repository.SaveException = new DbUpdateConcurrencyException("Changed concurrently.");

        var result = await service.CounterOfferAsync(OfferId, new CounterOfferRequest { Amount = 100m }, SellerId);

        Assert.Equal(ServiceStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task GetMyOffers_WithUnknownRole_ReturnsBadRequest()
    {
        var repository = new FakeOfferRepository();
        var service = new OfferQueries(repository);

        var result = await service.GetMyOffersAsync(BuyerId, "admin");

        Assert.Equal(ServiceStatus.BadRequest, result.Status);
        Assert.False(repository.ListedOffers);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  Buyer ", "Buyer")]
    [InlineData(" seller ", "seller")]
    public async Task GetMyOffers_WithValidOrNullRole_PassesTrimmedRole(string? role, string? expectedRole)
    {
        var repository = new FakeOfferRepository { Offer = NewOffer() };
        var service = new OfferQueries(repository);

        var result = await service.GetMyOffersAsync(BuyerId, role);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.True(repository.ListedOffers);
        Assert.Equal(expectedRole, repository.ListedRole);
        Assert.Single(result.Value!);
    }

    [Fact]
    public async Task GetOfferById_WhenOfferDoesNotExist_ReturnsNotFound()
    {
        var service = new OfferQueries(new FakeOfferRepository());

        var result = await service.GetByIdAsync(OfferId, BuyerId);

        Assert.Equal(ServiceStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task GetOfferById_ForOutsider_ReturnsForbidden()
    {
        var service = new OfferQueries(new FakeOfferRepository { Offer = NewOffer() });

        var result = await service.GetByIdAsync(OfferId, OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Fact]
    public async Task GetOfferById_ForOutsiderWhenListingMissing_ReturnsForbidden()
    {
        var offer = NewOffer();
        offer.ArtworkListing = null;
        var service = new OfferQueries(new FakeOfferRepository { Offer = offer });

        var result = await service.GetByIdAsync(OfferId, OutsiderId);

        Assert.Equal(ServiceStatus.Forbidden, result.Status);
    }

    [Theory]
    [InlineData(BuyerId)]
    [InlineData(SellerId)]
    public async Task GetOfferById_ForBuyerOrSeller_ReturnsMappedOffer(int userId)
    {
        var service = new OfferQueries(new FakeOfferRepository { Offer = NewOffer() });

        var result = await service.GetByIdAsync(OfferId, userId);

        Assert.Equal(ServiceStatus.Success, result.Status);
        Assert.Equal(OfferId, result.Value!.Id);
        Assert.Equal("Sunset over Vilnius", result.Value.ArtworkTitle);
        Assert.Equal("Ona", result.Value.BuyerDisplayName);
        Assert.Equal("Geronimo", result.Value.SellerDisplayName);
    }

    private static (
        OfferNegotiationService Service,
        FakeOfferRepository Repository,
        FakeOrderPlacementService Orders,
        RecordingNotificationService Notifications)
        CreateNegotiation(ArtistoDbContext db, Offer? offer)
    {
        var repository = new FakeOfferRepository { Offer = offer };
        var orders = new FakeOrderPlacementService();
        var notifications = new RecordingNotificationService();
        var service = new OfferNegotiationService(repository, orders, notifications, db, new ArtistoMetrics());
        return (service, repository, orders, notifications);
    }

    private static ArtworkListing NewListing(
        int? sellerId = SellerId,
        bool localPickupAvailable = true,
        ArtworkListingStatus status = ArtworkListingStatus.Available) => new()
        {
            Id = ListingId,
            Title = "Sunset over Vilnius",
            ImageUrl = "/api/artworklistings/10/image",
            Price = 120m,
            UserId = sellerId,
            User = sellerId is int id ? new User { Id = id, DisplayName = "Geronimo" } : null,
            LocalPickupAvailable = localPickupAvailable,
            Status = status
        };

    private static Offer NewOffer(
        OfferStatus status = OfferStatus.Pending,
        decimal amount = 80m,
        decimal? counterAmount = null,
        string? message = "Interested") => new()
        {
            Id = OfferId,
            ArtworkListingId = ListingId,
            ArtworkListing = NewListing(),
            BuyerId = BuyerId,
            Buyer = new User { Id = BuyerId, DisplayName = "Ona" },
            Amount = amount,
            Message = message,
            Status = status,
            CounterAmount = counterAmount
        };

    private static async Task<SqliteContextScope> CreateSqliteContextAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ArtistoDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new ArtistoDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return new SqliteContextScope(connection, context);
    }

    private sealed class SqliteContextScope(SqliteConnection connection, ArtistoDbContext context) : IAsyncDisposable
    {
        public ArtistoDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FakeOfferRepository : IOfferRepository
    {
        public bool BuyerExists { get; init; } = true;
        public ArtworkListing? Listing { get; set; }
        public Offer? Offer { get; init; }
        public int? InsertReturnId { get; init; } = OfferId;
        public Action? OnTryInsert { get; init; }
        public bool DeclineIfUnavailableResult { get; init; }
        public List<Offer> OpenOffers { get; set; } = new();
        public List<int> LateDeclinedBuyerIds { get; set; } = new();
        public Exception? SaveException { get; set; }
        public Offer? InsertedOffer { get; private set; }
        public int SaveCount { get; private set; }
        public bool ListedOffers { get; private set; }
        public string? ListedRole { get; private set; }

        public Task<bool> BuyerExistsAsync(int buyerId, CancellationToken cancellationToken) =>
            Task.FromResult(BuyerExists);

        public Task<ArtworkListing?> GetListingAsync(int listingId, CancellationToken cancellationToken) =>
            Task.FromResult(Listing?.Id == listingId ? Listing : null);

        public Task<int?> TryInsertAsync(Offer offer, CancellationToken cancellationToken)
        {
            InsertedOffer = offer;
            OnTryInsert?.Invoke();
            return Task.FromResult(InsertReturnId);
        }

        public Task<List<Offer>> GetOffersForUserAsync(int userId, string? role)
        {
            ListedOffers = true;
            ListedRole = role;
            return Task.FromResult(Offer is null ? new List<Offer>() : new List<Offer> { Offer });
        }

        public Task<Offer?> GetByIdAsync(int id) =>
            Task.FromResult(Offer?.Id == id ? Offer : null);

        public Task<Offer?> GetByIdForUpdateAsync(int id) =>
            Task.FromResult(Offer?.Id == id ? Offer : null);

        public Task<List<Offer>> GetOpenOffersForListingAsync(int listingId, int exceptOfferId) =>
            Task.FromResult(OpenOffers);

        public Task<List<int>> DeclineOpenOffersIfListingUnavailableAsync(int listingId, int exceptOfferId) =>
            Task.FromResult(LateDeclinedBuyerIds);

        public Task<bool> DeclineIfListingUnavailableAsync(int offerId) =>
            Task.FromResult(DeclineIfUnavailableResult);

        public Task SaveChangesAsync()
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }

            SaveCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeOrderPlacementService : IOrderPlacementService
    {
        public ServiceResult<OrderResponse> ResultToReturn { get; set; } =
            ServiceResult<OrderResponse>.Success(new OrderResponse { Id = 77 });
        public decimal? LastAgreedPrice { get; private set; }

        public Task<ServiceResult<OrderResponse>> CreateOrderAsync(CreateOrderRequest request, int buyerId) =>
            Task.FromResult(ResultToReturn);

        public Task<ServiceResult<OrderResponse>> CreateOrderFromOfferAsync(int listingId, int buyerId, decimal agreedPrice)
        {
            LastAgreedPrice = agreedPrice;
            return Task.FromResult(ResultToReturn);
        }
    }
}
