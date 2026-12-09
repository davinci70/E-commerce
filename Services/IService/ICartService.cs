namespace e_commerce.Services.IService;

public interface ICartService
{
    public Task<Result<CartResponse>> GetByCustomerIdAsync(string userId, CancellationToken cancellationToken = default);
    public Task<Result<CartResponse>> AddAsync(string userId, CartRequest request, CancellationToken cancellationToken = default);
    public Task<Result> RemoveItemAsync(string UserId, int productId, CancellationToken cancellationToken = default);
    public Task<Result> ClearAsync(string userId, CancellationToken cancellationToken = default);
}
