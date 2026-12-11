using ARTISTO.Models;

namespace ARTISTO.Services;

public static class CreatorRankCalculator
{
    public static CreatorRank Calculate(int completedSalesCount, int reviewCount, double? averageRating)
    {
        if (completedSalesCount >= 10 && reviewCount >= 5 && averageRating is >= 4.5)
        {
            return CreatorRank.Trusted;
        }

        if (completedSalesCount >= 3)
        {
            return CreatorRank.Rising;
        }

        return CreatorRank.New;
    }
}
