namespace e_commerce.Services.IService;

public interface IOrderService
{
    Task<Result<OrderResponse>> GetByIdAsync(int id, string userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<PaginatedList<GetAllOrdersResponse>>> GetAllAsync(RequestFilters filters, CancellationToken cancellationToken = default);
    Task<Result<PaginatedList<OrderResponse>>> GetByUserIdAsync(string userId, RequestFilters filters, CancellationToken cancellationToken = default);
    Task<Result<OrderResponse>> AddAsync(string userId, OrderRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdateAsync(int id, string userId, bool isAdmin, OrderRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdateStatusAsync(int id, string userId, bool isAdmin, OrderStatus.enOrderStatus newStatus, CancellationToken cancellationToken = default);
}
