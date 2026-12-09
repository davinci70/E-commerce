namespace e_commerce.Services.Service;

public class CartService(ApplicationDbContext context) : ICartService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<Result<CartResponse>> GetByCustomerIdAsync(string userId, CancellationToken cancellationToken = default)
    {
        var cart = await _context.Carts
            .Where(x => x.CreatedById == userId)
            .ProjectToType<CartResponse>()
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        return cart is null ? Result.Failure<CartResponse>(CartErrors.EmptyCart) : Result.Success(cart);
    }

    public async Task<Result<CartResponse>> AddAsync(string userId, CartRequest request, CancellationToken cancellationToken = default)
    {
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == request.ProductId && !p.IsDeleted, cancellationToken);

        if (product is null)
            return Result.Failure<CartResponse>(ProductErrors.ProductNotFound);

        var cart = await _context.Carts
            .Include(x => x.CartItems)
            .FirstOrDefaultAsync(x => x.CreatedById == userId, cancellationToken);

        if (cart is null)
        {
            cart = new Cart { CartItems = [] };
            await _context.Carts.AddAsync(cart, cancellationToken);
        }

        var existingItem = cart.CartItems.FirstOrDefault(ci => ci.ProductId == request.ProductId);
        var newQuantity = (existingItem?.Quantity ?? 0) + request.Quantity;

        if (newQuantity > product.StockQuantity)
            return Result.Failure<CartResponse>(ProductErrors.NotEnoughQuantity);

        if (newQuantity <= 0)
        {
            if (existingItem is not null)
                _context.CartItems.Remove(existingItem);
        }
        else if (existingItem is not null)
        {
            existingItem.Quantity = newQuantity;
        }
        else
        {
            cart.CartItems.Add(new CartItem
            {
                ProductId = request.ProductId,
                Quantity = newQuantity
            });
        }

        await _context.SaveChangesAsync(cancellationToken);
        await RecalculateTotalAsync(cart, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success(await ProjectAsync(cart.Id, cancellationToken));
    }

    public async Task<Result> ClearAsync(string userId, CancellationToken cancellationToken = default)
    {
        var cart = await _context.Carts.FirstOrDefaultAsync(x => x.CreatedById == userId, cancellationToken);

        if (cart is null)
            return Result.Failure(CartErrors.EmptyCart);

        _context.Carts.Remove(cart);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RemoveItemAsync(string userId, int productId, CancellationToken cancellationToken = default)
    {
        var cart = await _context.Carts
            .Include(x => x.CartItems)
            .FirstOrDefaultAsync(x => x.CreatedById == userId, cancellationToken);

        if (cart is null)
            return Result.Failure(CartErrors.EmptyCart);

        var item = cart.CartItems.FirstOrDefault(x => x.ProductId == productId);

        if (item is null)
            return Result.Failure(CartErrors.ItemNotFound);

        _context.CartItems.Remove(item);

        await _context.SaveChangesAsync(cancellationToken);
        await RecalculateTotalAsync(cart, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// The cart total is kept in step with the items it holds, priced the same way
    /// an order prices them, so what the customer sees matches what is charged.
    /// </summary>
    private async Task RecalculateTotalAsync(Cart cart, CancellationToken cancellationToken)
    {
        cart.TotalPrice = await _context.CartItems
            .Where(item => item.CartId == cart.Id)
            .Select(item => (item.Product.Price - item.Product.Discount) * item.Quantity)
            .SumAsync(cancellationToken);
    }

    private async Task<CartResponse> ProjectAsync(int cartId, CancellationToken cancellationToken) =>
        await _context.Carts
            .Where(cart => cart.Id == cartId)
            .ProjectToType<CartResponse>()
            .AsNoTracking()
            .FirstAsync(cancellationToken);
}
