namespace e_commerce.Services.IService;

public interface IPaymentService
{
    Task<Result<CreatePaymentResponse>> CreatePaymentAsync(int orderId, string userId, CancellationToken cancellationToken = default);
    Task<Result> WebhookAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives back what was collected for the order. Does nothing when the order was
    /// never paid, and fails when Stripe refuses the refund.
    /// </summary>
    Task<Result> RefundAsync(int orderId, CancellationToken cancellationToken = default);
}
