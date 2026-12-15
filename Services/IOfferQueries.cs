using ARTISTO.Models;

namespace ARTISTO.Services;

public interface IOfferQueries
{
    Task<ServiceResult<List<OfferResponse>>> GetMyOffersAsync(int userId, string? role);
    Task<ServiceResult<OfferResponse>> GetByIdAsync(int id, int userId);
}
