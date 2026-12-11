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

        if (payment is { IsRefunded: true })
            return Result.Failure<CreatePaymentResponse>(PaymentErrors.CancelledOrder);

        if (payment is { IsPaid: true })
            return Result.Failure<CreatePaymentResponse>(PaymentErrors.PaidOrder);

        // An attempt the customer abandoned (they closed the payment page) must not
        // lock the order out of ever being paid: reuse the intent while Stripe still
        // accepts it, and open a new one when it cannot be completed any more.
        if (payment is not null)
        {
            var reusableClientSecret = await TryReuseIntentAsync(payment, order.TotalPrice, cancellationToken);

            if (reusableClientSecret is not null)
                return Result.Success(new CreatePaymentResponse(reusableClientSecret));
        }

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
        // static configuration, so two concurrent requests cannot overwrite it. The
        // idempotency key is fixed for the first attempt and keyed by the intent it
        // replaces afterwards, so a double click cannot open two intents.
        var requestOptions = new RequestOptions
        {
            ApiKey = _stripeSettings.SecretKey,
            IdempotencyKey = $"order-{order.Id}-{payment?.PaymentIntentId ?? "new"}"
        };

        var paymentIntent = await new PaymentIntentService().CreateAsync(options, requestOptions, cancellationToken);

        if (payment is null)
        {
            payment = new Payment { OrderId = order.Id, Provider = "Stripe" };
            _context.Payments.Add(payment);
        }

        payment.Amount = order.TotalPrice;
        payment.IsPaid = false;
        payment.PaymentIntentId = paymentIntent.Id;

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
            // The Stripe CLI and the account's webhook endpoints can send events tagged with an
            // API version older than the one this Stripe.net build targets. The signature is still
            // valid, so parse the event instead of rejecting it over the version tag.
            stripeEvent = EventUtility.ConstructEvent(json, signature, _stripeSettings.WebhookSecret, throwOnApiVersionMismatch: false);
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

    public async Task<Result> RefundAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var payment = await _context.Payments
            .FirstOrDefaultAsync(p => p.OrderId == orderId, cancellationToken);

        // Nothing was collected, so there is nothing to give back.
        if (payment is null || !payment.IsPaid || payment.IsRefunded)
            return Result.Success();

        if (string.IsNullOrWhiteSpace(payment.PaymentIntentId))
        {
            _logger.LogError("Order {OrderId} is marked paid but carries no payment intent to refund", orderId);

            return Result.Failure(PaymentErrors.RefundFailed);
        }

        try
        {
            await new RefundService().CreateAsync(
                new RefundCreateOptions { PaymentIntent = payment.PaymentIntentId },
                new RequestOptions
                {
                    ApiKey = _stripeSettings.SecretKey,
                    IdempotencyKey = $"refund-order-{orderId}"
                },
                cancellationToken);
        }
        catch (StripeException exception)
        {
            _logger.LogError(exception, "Stripe refused the refund for order {OrderId}", orderId);

            return Result.Failure(PaymentErrors.RefundFailed);
        }

        payment.IsRefunded = true;
        payment.RefundedOn = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Refunded order {OrderId}", orderId);

        return Result.Success();
    }

    /// <summary>
    /// Returns the client secret of an intent that can still be paid, or null when the
    /// previous attempt can no longer be completed and a new intent has to be opened.
    /// </summary>
    private async Task<string?> TryReuseIntentAsync(Payment payment, decimal expectedTotal, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payment.PaymentIntentId))
            return null;

        PaymentIntent intent;

        try
        {
            intent = await new PaymentIntentService().GetAsync(
                payment.PaymentIntentId,
                new PaymentIntentGetOptions(),
                new RequestOptions { ApiKey = _stripeSettings.SecretKey },
                cancellationToken);
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "Could not read payment intent {IntentId}", payment.PaymentIntentId);

            return null;
        }

        var canStillBePaid = intent.Status is "requires_payment_method" or "requires_confirmation" or "requires_action";

        if (!canStillBePaid || intent.Amount != (long)(expectedTotal * 100))
            return null;

        return intent.ClientSecret;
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

        // Handing over the goods for less money than they cost, or in another
        // currency, is a loss nobody would notice. A mismatch is refused and left to
        // a human instead of being logged and then fulfilled anyway.
        if (paymentIntent.Status != "succeeded" ||
            paymentIntent.AmountReceived != expectedAmount ||
            !string.Equals(paymentIntent.Currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(
                "Refusing to mark order {OrderId} paid: the intent carried {Amount} {Currency} in status {Status}, but {Expected} {ExpectedCurrency} was expected",
                orderId,
                paymentIntent.AmountReceived,
                paymentIntent.Currency,
                paymentIntent.Status,
                expectedAmount,
                Currency);

            // Answered with a 2xx on purpose: Stripe would retry a rejected event
            // forever and the payload would never change.
            return Result.Success();
        }

        payment.IsPaid = true;
        payment.PaymentIntentId = paymentIntent.Id;

        var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is { Status: OrderStatus.enOrderStatus.Pending })
            order.Status = OrderStatus.enOrderStatus.Processing;

        await _context.SaveChangesAsync(cancellationToken);

        // The customer cancelled while the payment was still in flight. Keeping money
        // for an order that will not ship is not an option, so it goes straight back.
        if (order is { Status: OrderStatus.enOrderStatus.Cancelled })
        {
            _logger.LogWarning("Order {OrderId} was paid after it was cancelled; refunding it", orderId);

            return await RefundAsync(orderId, cancellationToken);
        }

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
