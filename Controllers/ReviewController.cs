namespace e_commerce.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ReviewController(IReviewService reviewService) : ControllerBase
{
    private readonly IReviewService _reviewService = reviewService;

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get([FromRoute] int id, CancellationToken cancellationToken)
    {
        var result = await _reviewService.GetAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpPost("")]
    [HasPermission(Permissions.AddReviews)]
    public async Task<IActionResult> Add([FromBody] ReviewRequest request, CancellationToken cancellationToken)
    {
        var result = await _reviewService.AddAsync(User.GetUserId()!, request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.ToProblem();
    }

    [HttpPut("{id:int}")]
    [HasPermission(Permissions.UpdateReviews)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateReviewRequest request, CancellationToken cancellationToken)
    {
        var result = await _reviewService.UpdateAsync(id, User.GetUserId()!, request, cancellationToken);

        return result.IsSuccess ? NoContent() : result.ToProblem();
    }

    [HttpDelete("{id:int}")]
    [HasPermission(Permissions.DeleteReviews)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        var result = await _reviewService.DeleteAsync(id, User.GetUserId()!, cancellationToken);

        return result.IsSuccess ? NoContent() : result.ToProblem();
    }

    [HttpGet("customer-reviews")]
    [HasPermission(Permissions.GetReviews)]
    public async Task<IActionResult> GetUserReviews([FromQuery] RequestFilters filters, CancellationToken cancellationToken)
    {
        var result = await _reviewService.GetUserReviewsAsync(User.GetUserId()!, filters, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpGet("{productId:int}/product-reviews")]
    [AllowAnonymous]
    public async Task<IActionResult> GetProductReviews([FromRoute] int productId, [FromQuery] RequestFilters filters, CancellationToken cancellationToken)
    {
        var result = await _reviewService.GetProductReviewsAsync(productId, filters, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpGet("{productId:int}/rating")]
    [AllowAnonymous]
    public async Task<IActionResult> GetProductRating([FromRoute] int productId, CancellationToken cancellationToken)
    {
        var result = await _reviewService.GetProductRatingAsync(productId, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }
}
