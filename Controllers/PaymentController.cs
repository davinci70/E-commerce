namespace e_commerce.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class PaymentController(IPaymentService paymentService) : ControllerBase
{
    private readonly IPaymentService _paymentService = paymentService;

    [HttpPost("{orderId:int}")]
    [HasPermission(Permissions.CreatePayment)]
    public async Task<IActionResult> Pay([FromRoute] int orderId, CancellationToken cancellationToken)
    {
        var result = await _paymentService.CreatePaymentAsync(orderId, User.GetUserId()!, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    /// <summary>
    /// Called by Stripe, not by a signed-in user, so it cannot require a JWT.
    /// Authenticity comes from the Stripe-Signature header instead.
    /// </summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook(CancellationToken cancellationToken)
    {
        var result = await _paymentService.WebhookAsync(cancellationToken);

        return result.IsSuccess ? Ok() : result.ToProblem();
    }
}
