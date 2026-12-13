using ARTISTO.Models;
using ARTISTO.Services;
using Xunit;

namespace ARTISTO.Tests;

public class CreatorRankCalculatorTests
{
    [Theory]
    [InlineData(0, 0, null, CreatorRank.New)]
    [InlineData(2, 0, null, CreatorRank.New)]
    [InlineData(2, 2, 5.0, CreatorRank.New)]
    [InlineData(3, 0, null, CreatorRank.Rising)]
    [InlineData(3, 1, 5.0, CreatorRank.Rising)]
    [InlineData(3, 1, 1.0, CreatorRank.Rising)]
    [InlineData(3, 2, 3.9, CreatorRank.Rising)]
    [InlineData(3, 2, 4.0, CreatorRank.Rising)]
    [InlineData(10, 0, null, CreatorRank.Rising)]
    [InlineData(9, 5, 4.5, CreatorRank.Rising)]
    [InlineData(10, 4, 4.5, CreatorRank.Rising)]
    [InlineData(10, 5, 4.4, CreatorRank.Rising)]
    [InlineData(10, 5, 4.49, CreatorRank.Rising)]
    [InlineData(10, 5, 4.5, CreatorRank.Trusted)]
    [InlineData(20, 10, 5.0, CreatorRank.Trusted)]
    [InlineData(20, 10, 2.0, CreatorRank.Rising)]
    public void Calculate_ReturnsHighestEligibleRank(int sales, int reviews, double? averageRating, CreatorRank expected)
    {
        Assert.Equal(expected, CreatorRankCalculator.Calculate(sales, reviews, averageRating));
    }
}
