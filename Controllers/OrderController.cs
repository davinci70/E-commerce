namespace e_commerce.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class OrderController(IOrderService orderService) : ControllerBase
{
    private readonly IOrderService _orderService = orderService;

    private bool IsAdmin => User.IsInRole(DefaultRoles.Admin);

    [HttpGet("{id:int}")]
    [HasPermission(Permissions.GetOrderInfo)]
    public async Task<IActionResult> Get([FromRoute] int id, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetByIdAsync(id, User.GetUserId()!, IsAdmin, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpGet("customer-orders")]
    [HasPermission(Permissions.GetOrderInfo)]
    public async Task<IActionResult> GetByUserId([FromQuery] RequestFilters filters, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetByUserIdAsync(User.GetUserId()!, filters, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpGet("")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> GetAll([FromQuery] RequestFilters filters, CancellationToken cancellationToken)
    {
        var result = await _orderService.GetAllAsync(filters, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }

    [HttpPost("")]
    [HasPermission(Permissions.PlaceOrder)]
    public async Task<IActionResult> Add([FromBody] OrderRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.AddAsync(User.GetUserId()!, request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.ToProblem();
    }

    [HttpPost("add-by-admin/{userId}")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> AddByAdmin([FromRoute] string userId, [FromBody] OrderRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.AddAsync(userId, request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.ToProblem();
    }

    [HttpPut("{id:int}")]
    [HasPermission(Permissions.UpdateOrder)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] OrderRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.UpdateAsync(id, User.GetUserId()!, IsAdmin, request, cancellationToken);

        return result.IsSuccess ? NoContent() : result.ToProblem();
    }

    [HttpPut("update-by-admin/{id:int}/userId/{userId}")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> UpdateByAdmin([FromRoute] int id, [FromRoute] string userId, [FromBody] OrderRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.UpdateAsync(id, userId, isAdmin: true, request, cancellationToken);

        return result.IsSuccess ? NoContent() : result.ToProblem();
    }

    [HttpPut("{id:int}/status")]
    [HasPermission(Permissions.UpdateOrder)]
    public async Task<IActionResult> UpdateStatus(
        [FromRoute] int id,
        [FromQuery] OrderStatus.enOrderStatus status,
        CancellationToken cancellationToken)
    {
        var result = await _orderService.UpdateStatusAsync(id, User.GetUserId()!, IsAdmin, status, cancellationToken);

        return result.IsSuccess ? NoContent() : result.ToProblem();
    }
}
