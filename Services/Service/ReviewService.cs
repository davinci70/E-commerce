namespace e_commerce.Services.Service;

public class ReviewService(ApplicationDbContext context) : IReviewService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<Result<ReviewResponse>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var review = await _context.Reviews
            .Where(x => x.Id == id)
            .ProjectToType<ReviewResponse>()
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        return review is not null ? Result.Success(review) : Result.Failure<ReviewResponse>(ReviewErrors.NotFound);
    }

    public async Task<Result<PaginatedList<ReviewResponse>>> GetUserReviewsAsync(string userId, RequestFilters filters, CancellationToken cancellationToken = default)
    {
        var source = _context.Reviews
            .Where(x => x.CreatedById == userId)
            .OrderByDescending(x => x.CreatedOn)
            .ProjectToType<ReviewResponse>()
            .AsNoTracking();

        return Result.Success(await PaginatedList<ReviewResponse>.CreateAsync(source, filters.PageNumber, filters.PageSize, cancellationToken));
    }

    public async Task<Result<PaginatedList<ReviewResponse>>> GetProductReviewsAsync(int productId, RequestFilters filters, CancellationToken cancellationToken = default)
    {
        var source = _context.Reviews
            .Where(x => x.ProductId == productId)
            .OrderByDescending(x => x.CreatedOn)
            .ProjectToType<ReviewResponse>()
            .AsNoTracking();

        return Result.Success(await PaginatedList<ReviewResponse>.CreateAsync(source, filters.PageNumber, filters.PageSize, cancellationToken));
    }

    public async Task<Result<ProductRatingResponse>> GetProductRatingAsync(int productId, CancellationToken cancellationToken = default)
    {
        var rating = await _context.Reviews
            .Where(x => x.ProductId == productId)
            .GroupBy(_ => 1)
            .Select(group => new ProductRatingResponse(productId, group.Average(x => (double)x.Rate), group.Count()))
            .FirstOrDefaultAsync(cancellationToken);

        // A product with no reviews has a rating of zero rather than an error.
        return Result.Success(rating ?? new ProductRatingResponse(productId, 0, 0));
    }

    public async Task<Result<ReviewResponse>> AddAsync(string userId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
        var productExists = await _context.Products
            .AnyAsync(p => p.Id == request.ProductId && !p.IsDeleted, cancellationToken);

        if (!productExists)
            return Result.Failure<ReviewResponse>(ProductErrors.ProductNotFound);

        var alreadyReviewed = await _context.Reviews
            .AnyAsync(r => r.ProductId == request.ProductId && r.CreatedById == userId, cancellationToken);

        if (alreadyReviewed)
            return Result.Failure<ReviewResponse>(ReviewErrors.AlreadyReviewed);

        var review = request.Adapt<Review>();
        review.CreatedById = userId;

        await _context.Reviews.AddAsync(review, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success(review.Adapt<ReviewResponse>());
    }

    public async Task<Result> UpdateAsync(int id, string userId, UpdateReviewRequest request, CancellationToken cancellationToken = default)
    {
        var review = await _context.Reviews
            .FirstOrDefaultAsync(x => x.Id == id && x.CreatedById == userId, cancellationToken);

        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        review = request.Adapt(review);

        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> DeleteAsync(int id, string userId, CancellationToken cancellationToken = default)
    {
        var review = await _context.Reviews
            .FirstOrDefaultAsync(x => x.Id == id && x.CreatedById == userId, cancellationToken);

        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        _context.Reviews.Remove(review);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
