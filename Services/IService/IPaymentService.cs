namespace e_commerce.Services.IService;

public interface IPaymentService
{
    Task<Result<CreatePaymentResponse>> CreatePaymentAsync(int orderId, string userId, CancellationToken cancellationToken = default);
    Task<Result> WebhookAsync(CancellationToken cancellationToken = default);
}
