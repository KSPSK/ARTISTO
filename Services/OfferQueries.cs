using ARTISTO.Data;
using ARTISTO.Models;

namespace ARTISTO.Services;

public sealed class OfferQueries(IOfferRepository offers) : IOfferQueries
{
    public async Task<ServiceResult<List<OfferResponse>>> GetMyOffersAsync(int userId, string? role)
    {
        var trimmedRole = role?.Trim();

        if (!string.IsNullOrEmpty(trimmedRole)
            && !string.Equals(trimmedRole, "buyer", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(trimmedRole, "seller", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<List<OfferResponse>>.BadRequest("Role must be either 'buyer' or 'seller'.");
        }

        var list = await offers.GetOffersForUserAsync(userId, trimmedRole);
        return ServiceResult<List<OfferResponse>>.Success(list.Select(OfferResponseMapper.ToResponse).ToList());
    }

    public async Task<ServiceResult<OfferResponse>> GetByIdAsync(int id, int userId)
    {
        var offer = await offers.GetByIdAsync(id);
        if (offer is null)
        {
            return ServiceResult<OfferResponse>.NotFound($"Offer {id} was not found.");
        }

        if (offer.BuyerId != userId && offer.ArtworkListing?.UserId != userId)
        {
            return ServiceResult<OfferResponse>.Forbidden();
        }

        return ServiceResult<OfferResponse>.Success(OfferResponseMapper.ToResponse(offer));
    }
}
