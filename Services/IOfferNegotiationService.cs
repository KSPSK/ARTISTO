using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOfferNegotiationService
{
    Task<ServiceResult<OfferResponse>> AcceptOfferAsync(int id, int userId);
    Task<ServiceResult<OfferResponse>> DeclineOfferAsync(int id, int userId);
    Task<ServiceResult<OfferResponse>> CounterOfferAsync(int id, CounterOfferRequest request, int userId);
}
