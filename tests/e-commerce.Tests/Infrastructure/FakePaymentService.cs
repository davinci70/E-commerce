using e_commerce.Services.IService;

namespace e_commerce.Tests.Infrastructure;

/// <summary>
/// Stands in for Stripe in tests: records the refunds it was asked for and answers with
/// whatever the test decided, so the order rules can be checked without a network call.
/// </summary>
internal sealed class FakePaymentService : IPaymentService
{
    public bool RefundSucceeds { get; set; } = true;

    public List<int> RefundedOrders { get; } = [];

    public Task<Result<CreatePaymentResponse>> CreatePaymentAsync(
        int orderId,
        string userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure<CreatePaymentResponse>(PaymentErrors.OngoingPayment));

    public Task<Result> WebhookAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Success());

    public Task<Result> RefundAsync(int orderId, CancellationToken cancellationToken = default)
    {
        RefundedOrders.Add(orderId);

        return Task.FromResult(RefundSucceeds
            ? Result.Success()
            : Result.Failure(PaymentErrors.RefundFailed));
    }
}
