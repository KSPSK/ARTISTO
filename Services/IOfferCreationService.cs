using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOfferCreationService
{
    Task<ServiceResult<OfferResponse>> CreateOfferAsync(CreateOfferRequest request, int buyerId, CancellationToken cancellationToken);
}
