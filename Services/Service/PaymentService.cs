using Stripe;
using System.Text;

namespace e_commerce.Services.Service;

public class PaymentService(
    ApplicationDbContext context,
    IHttpContextAccessor httpContextAccessor,
    IOptions<StripeSettings> stripeSettings,
    ILogger<PaymentService> logger) : IPaymentService
{
    private const string Currency = "egp";

    private readonly ApplicationDbContext _context = context;
    private readonly IHttpContextAccessor _httpContextAccessor = httpContextAccessor;
    private readonly StripeSettings _stripeSettings = stripeSettings.Value;
    private readonly ILogger<PaymentService> _logger = logger;

    public async Task<Result<CreatePaymentResponse>> CreatePaymentAsync(int orderId, string userId, CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .FirstOrDefaultAsync(x => x.Id == orderId && x.CreatedById == userId, cancellationToken);

        if (order is null)
            return Result.Failure<CreatePaymentResponse>(OrderErrors.NotFound);

        if (order.Status is OrderStatus.enOrderStatus.Cancelled)
            return Result.Failure<CreatePaymentResponse>(PaymentErrors.CancelledOrder);

        var payment = await _context.Payments
            .FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

        if (payment is { IsPaid: true })
            return Result.Failure<CreatePaymentResponse>(PaymentErrors.PaidOrder);

        if (payment is not null)
            return Result.Failure<CreatePaymentResponse>(PaymentErrors.OngoingPayment);

        var options = new PaymentIntentCreateOptions
        {
            Amount = (long)(order.TotalPrice * 100), // Stripe expects the amount in the smallest currency unit
            Currency = Currency,
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true },
            Metadata = new Dictionary<string, string>
            {
                { "orderId", order.Id.ToString() },
                { "userId", userId }
            }
        };

        // The API key is passed per request instead of being assigned to Stripe's
        // static configuration, so two concurrent requests cannot overwrite it.
        var requestOptions = new RequestOptions
        {
            ApiKey = _stripeSettings.SecretKey,
            IdempotencyKey = $"order-{order.Id}-{order.TotalPrice:0.00}"
        };

        var paymentIntent = await new PaymentIntentService().CreateAsync(options, requestOptions, cancellationToken);

        _context.Payments.Add(new Payment
        {
            OrderId = order.Id,
            Amount = order.TotalPrice,
            Provider = "Stripe",
            IsPaid = false
        });

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created Stripe payment intent for order {OrderId}", order.Id);

        return Result.Success(new CreatePaymentResponse(paymentIntent.ClientSecret));
    }

    public async Task<Result> WebhookAsync(CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
            return Result.Failure(PaymentErrors.WebhookFailed);

        string json;
        using (var reader = new StreamReader(httpContext.Request.Body, Encoding.UTF8))
            json = await reader.ReadToEndAsync(cancellationToken);

        var signature = httpContext.Request.Headers["Stripe-Signature"].ToString();

        if (string.IsNullOrWhiteSpace(signature))
            return Result.Failure(PaymentErrors.MissingSignature);

        Event stripeEvent;

        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, signature, _stripeSettings.WebhookSecret);
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "Rejected a Stripe webhook whose signature could not be verified");
            return Result.Failure(PaymentErrors.InvalidSignature);
        }

        return stripeEvent.Type switch
        {
            StripeEvents.PaymentIntentSucceeded => await HandlePaymentSucceededAsync(stripeEvent, cancellationToken),
            StripeEvents.PaymentIntentFailed => HandlePaymentFailed(stripeEvent),
            _ => Result.Success()
        };
    }

    private async Task<Result> HandlePaymentSucceededAsync(Event stripeEvent, CancellationToken cancellationToken)
    {
        if (stripeEvent.Data.Object is not PaymentIntent paymentIntent)
            return Result.Success();

        if (!paymentIntent.Metadata.TryGetValue("orderId", out var rawOrderId) ||
            !int.TryParse(rawOrderId, out var orderId))
        {
            _logger.LogWarning("Stripe event {EventId} carries no usable orderId", stripeEvent.Id);
            return Result.Success();
        }

        var payment = await _context.Payments
            .FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

        if (payment is null)
        {
            _logger.LogWarning("Stripe event {EventId} references unknown order {OrderId}", stripeEvent.Id, orderId);
            return Result.Success();
        }

        // Stripe retries a webhook until it gets a 2xx, so the same event can arrive twice.
        if (payment.IsPaid)
            return Result.Success();

        var expectedAmount = (long)(payment.Amount * 100);

        if (paymentIntent.AmountReceived < expectedAmount)
        {
            _logger.LogWarning(
                "Order {OrderId} received {Received} but {Expected} was expected",
                orderId,
                paymentIntent.AmountReceived,
                expectedAmount);
        }

        payment.IsPaid = true;

        var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is { Status: OrderStatus.enOrderStatus.Pending })
            order.Status = OrderStatus.enOrderStatus.Processing;

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Order {OrderId} marked as paid", orderId);

        return Result.Success();
    }

    private Result HandlePaymentFailed(Event stripeEvent)
    {
        _logger.LogWarning("Payment failed for Stripe event {EventId}", stripeEvent.Id);

        // Nothing to unwind here: the order keeps its stock reservation and stays
        // unpaid, so the customer can retry with a different card.
        return Result.Success();
    }
}
