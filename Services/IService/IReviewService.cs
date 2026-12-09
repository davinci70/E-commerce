namespace e_commerce.Services.IService;

public interface IReviewService
{
    Task<Result<ReviewResponse>> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<PaginatedList<ReviewResponse>>> GetUserReviewsAsync(string userId, RequestFilters filters, CancellationToken cancellationToken = default);
    Task<Result<PaginatedList<ReviewResponse>>> GetProductReviewsAsync(int productId, RequestFilters filters, CancellationToken cancellationToken = default);
    Task<Result<ProductRatingResponse>> GetProductRatingAsync(int productId, CancellationToken cancellationToken = default);
    Task<Result<ReviewResponse>> AddAsync(string userId, ReviewRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdateAsync(int id, string userId, UpdateReviewRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, string userId, CancellationToken cancellationToken = default);
}
