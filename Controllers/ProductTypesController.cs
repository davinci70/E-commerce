namespace e_commerce.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ProductTypesController(IProductTypeService productTypeService) : ControllerBase
{
    private readonly IProductTypeService _productTypeService = productTypeService;

    [HttpGet("")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAll([FromQuery] RequestFilters filters, CancellationToken cancellationToken)
    {
        var result = await _productTypeService.GetAllAsync(filters, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.ToProblem();
    }
    
    [HttpGet("Lockup")]
    [AllowAnonymous]
    public async Task<IActionResult> GetLockup(CancellationToken cancellationToken)
    {
        return Ok(await _productTypeService.LockupAsync(cancellationToken));
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var resut = await _productTypeService.GetAsync(id, cancellationToken);

        return resut.IsSuccess
            ? Ok(resut.Value)
            : resut.ToProblem();
    }

    [HttpPost("")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> Add([FromForm] ProductTypeRequest request, CancellationToken cancellationToken)
    {
        var result = await _productTypeService.AddAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.ToProblem();
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> Update(int id,[FromForm]  ProductTypeRequest request, CancellationToken cancellationToken)
    {
        var result = await _productTypeService.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? NoContent() 
            : result.ToProblem();
    }
    
    [HttpDelete("{id:int}")]
    [Authorize(Roles = DefaultRoles.Admin)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _productTypeService.DeleteAsync(id, cancellationToken);

        return result.IsSuccess
            ? NoContent() 
            : result.ToProblem();
    }
}
