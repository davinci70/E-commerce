namespace e_commerce.Tests;

public class ReviewServiceTests
{
    [Fact]
    public async Task A_customer_cannot_review_the_same_product_twice()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context);
        var service = new ReviewService(context);

        var first = await service.AddAsync(catalog.UserId, new ReviewRequest(catalog.ProductId, 5, "Excellent"));
        var second = await service.AddAsync(catalog.UserId, new ReviewRequest(catalog.ProductId, 1, "Changed my mind"));

        Assert.True(first.IsSuccess, first.Error.Description);
        Assert.True(second.IsFailure);
        Assert.Equal(ReviewErrors.AlreadyReviewed.Code, second.Error.Code);
        Assert.Equal(1, await context.Reviews.CountAsync());
    }

    [Fact]
    public async Task A_product_without_reviews_reports_a_zero_rating_instead_of_an_error()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context);

        var result = await new ReviewService(context).GetProductRatingAsync(catalog.ProductId);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.ReviewCount);
        Assert.Equal(0d, result.Value.AverageRate);
    }
}
