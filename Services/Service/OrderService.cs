namespace e_commerce.Services.Service;

public class OrderService(ApplicationDbContext context, IPaymentService paymentService, ILogger<OrderService> logger) : IOrderService
{
    private static readonly string[] SortableColumns =
        [nameof(Order.Id), nameof(Order.CreatedOn), nameof(Order.TotalPrice), nameof(Order.Status)];

    private readonly ApplicationDbContext _context = context;
    private readonly IPaymentService _paymentService = paymentService;
    private readonly ILogger<OrderService> _logger = logger;

    public async Task<Result<OrderResponse>> GetByIdAsync(int id, string userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .Where(o => o.Id == id && (isAdmin || o.CreatedById == userId))
            .ProjectToType<OrderResponse>()
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        return order is not null ? Result.Success(order) : Result.Failure<OrderResponse>(OrderErrors.NotFound);
    }

    public async Task<Result<PaginatedList<GetAllOrdersResponse>>> GetAllAsync(RequestFilters filters, CancellationToken cancellationToken = default)
    {
        var source = _context.Orders
            .ApplySort(filters, SortableColumns)
            .ProjectToType<GetAllOrdersResponse>()
            .AsNoTracking();

        var orders = await PaginatedList<GetAllOrdersResponse>.CreateAsync(source, filters.PageNumber, filters.PageSize, cancellationToken);

        return Result.Success(orders);
    }

    public async Task<Result<PaginatedList<OrderResponse>>> GetByUserIdAsync(string userId, RequestFilters filters, CancellationToken cancellationToken = default)
    {
        var source = _context.Orders
            .Where(o => o.CreatedById == userId)
            .ApplySort(filters, SortableColumns)
            .ProjectToType<OrderResponse>()
            .AsNoTracking();

        var orders = await PaginatedList<OrderResponse>.CreateAsync(source, filters.PageNumber, filters.PageSize, cancellationToken);

        return Result.Success(orders);
    }

    public async Task<Result<OrderResponse>> AddAsync(string userId, OrderRequest request, CancellationToken cancellationToken = default)
    {
        if (request.OrderItems is null || request.OrderItems.Count == 0)
            return Result.Failure<OrderResponse>(OrderErrors.EmptyOrderItems);

        var hasAddress = await _context.Addresses
            .AnyAsync(a => a.Id == request.ShippingAddressId && a.UserId == userId && !a.IsDeleted, cancellationToken);

        if (!hasAddress)
            return Result.Failure<OrderResponse>(AddressErrors.NonRelatedAddress);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var reservation = await ReserveStockAsync(request.OrderItems, cancellationToken);

            if (reservation.IsFailure)
                return Result.Failure<OrderResponse>(reservation.Error);

            var order = new Order
            {
                CreatedById = userId,
                ShippingAddressId = request.ShippingAddressId,
                Status = OrderStatus.enOrderStatus.Pending,
                TotalPrice = reservation.Value.TotalPrice,
                OrderItems = reservation.Value.Items
            };

            await _context.Orders.AddAsync(order, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            // The order owns these lines now, so the cart starts empty again.
            var cart = await _context.Carts
                .Include(c => c.CartItems)
                .FirstOrDefaultAsync(c => c.CreatedById == userId, cancellationToken);

            if (cart is not null)
            {
                _context.Carts.Remove(cart);
                await _context.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Order {OrderId} placed by {UserId} for {Total}", order.Id, userId, order.TotalPrice);

            var created = await GetByIdAsync(order.Id, userId, isAdmin: false, cancellationToken);

            return created.IsSuccess ? created : Result.Failure<OrderResponse>(OrderErrors.NotFound);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<Result> UpdateAsync(int id, string userId, bool isAdmin, OrderRequest request, CancellationToken cancellationToken = default)
    {
        if (request.OrderItems is null || request.OrderItems.Count == 0)
            return Result.Failure(OrderErrors.EmptyOrderItems);

        var order = await _context.Orders
            .Include(o => o.OrderItems)
            .FirstOrDefaultAsync(o => o.Id == id && (isAdmin || o.CreatedById == userId), cancellationToken);

        if (order is null)
            return Result.Failure(OrderErrors.NotFound);

        // Changing the lines of a paid order would leave the money collected and the
        // total different; the customer has to cancel instead, which refunds it.
        var isPaid = await _context.Payments
            .AnyAsync(p => p.OrderId == order.Id && p.IsPaid && !p.IsRefunded, cancellationToken);

        if (isPaid)
            return Result.Failure(OrderErrors.PaidOrderCannotBeModified);

        var blocked = order.Status switch
        {
            OrderStatus.enOrderStatus.Cancelled => OrderErrors.CancelledOrder,
            OrderStatus.enOrderStatus.Shipped => OrderErrors.ShippedOrder,
            OrderStatus.enOrderStatus.Delivered => OrderErrors.DeliveredOrder,
            _ => null
        };

        if (blocked is not null)
            return Result.Failure(blocked);

        var hasAddress = await _context.Addresses
            .AnyAsync(a => a.Id == request.ShippingAddressId && a.UserId == order.CreatedById && !a.IsDeleted, cancellationToken);

        if (!hasAddress)
            return Result.Failure(AddressErrors.NonRelatedAddress);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // Put the previous lines back on the shelf before reserving the new ones.
            foreach (var existingItem in order.OrderItems.ToList())
            {
                var productId = existingItem.ProductId;
                var quantity = existingItem.Quantity;

                await _context.Products
                    .Where(p => p.Id == productId)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(p => p.StockQuantity, p => p.StockQuantity + quantity),
                        cancellationToken);
            }

            var reservation = await ReserveStockAsync(request.OrderItems, cancellationToken);

            if (reservation.IsFailure)
                return Result.Failure(reservation.Error);

            _context.OrderItems.RemoveRange(order.OrderItems);
            order.OrderItems.Clear();

            foreach (var item in reservation.Value.Items)
                order.OrderItems.Add(item);

            order.ShippingAddressId = request.ShippingAddressId;
            order.TotalPrice = reservation.Value.TotalPrice;

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Order {OrderId} updated by {UserId}", order.Id, userId);

            return Result.Success();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<Result> UpdateStatusAsync(int id, string userId, bool isAdmin, OrderStatus.enOrderStatus newStatus, CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .Include(o => o.OrderItems)
            .FirstOrDefaultAsync(o => o.Id == id && (isAdmin || o.CreatedById == userId), cancellationToken);

        if (order is null)
            return Result.Failure(OrderErrors.NotFound);

        if (!isAdmin && !OrderStatus.IsCustomerAllowed(newStatus))
            return Result.Failure(OrderErrors.CustomerCannotChangeStatus);

        if (order.Status == newStatus)
            return Result.Success();

        if (!OrderStatus.CanTransition(order.Status, newStatus))
            return Result.Failure(OrderErrors.InvalidStatusTransition);

        var previousStatus = order.Status;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            if (newStatus is OrderStatus.enOrderStatus.Cancelled)
            {
                // The money goes back before the order stops being cancellable. When
                // Stripe refuses, the order is left exactly as it was.
                var refund = await _paymentService.RefundAsync(order.Id, cancellationToken);

                if (refund.IsFailure)
                {
                    await transaction.RollbackAsync(CancellationToken.None);

                    return Result.Failure(refund.Error);
                }
            }

            // The status change is what makes cancelling safe to run twice: the UPDATE
            // only matches while the order still holds the status that was read, so a
            // second request loses the race instead of releasing the stock again.
            var changed = await _context.Orders
                .Where(candidate => candidate.Id == order.Id && candidate.Status == previousStatus)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(candidate => candidate.Status, newStatus),
                    cancellationToken);

            if (changed == 0)
            {
                await transaction.RollbackAsync(CancellationToken.None);

                return Result.Failure(OrderErrors.InvalidStatusTransition);
            }

            if (newStatus is OrderStatus.enOrderStatus.Cancelled)
            {
                // Cancelling releases the reserved units.
                foreach (var item in order.OrderItems.ToList())
                {
                    var productId = item.ProductId;
                    var quantity = item.Quantity;

                    await _context.Products
                        .Where(p => p.Id == productId)
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(p => p.StockQuantity, p => p.StockQuantity + quantity),
                            cancellationToken);
                }
            }

            order.Status = newStatus;

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation("Order {OrderId} moved to {Status} by {UserId}", order.Id, newStatus, userId);

            return Result.Success();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Takes the requested units off the shelf with a conditional UPDATE, so two
    /// orders racing for the last units cannot both succeed, and prices every line
    /// with the discounted price the cart shows.
    /// </summary>
    private async Task<Result<(List<OrderItem> Items, decimal TotalPrice)>> ReserveStockAsync(
        List<OrderItemRequest> requestedItems,
        CancellationToken cancellationToken)
    {
        var items = new List<OrderItem>();
        decimal totalPrice = 0;

        foreach (var item in requestedItems)
        {
            if (item.Quantity <= 0)
                return Result.Failure<(List<OrderItem>, decimal)>(ProductErrors.InvalidQuantity);

            var product = await _context.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == item.ProductId && !p.IsDeleted, cancellationToken);

            if (product is null)
                return Result.Failure<(List<OrderItem>, decimal)>(ProductErrors.ProductNotFound);

            var reserved = await _context.Products
                .Where(p => p.Id == item.ProductId && !p.IsDeleted && p.StockQuantity >= item.Quantity)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(p => p.StockQuantity, p => p.StockQuantity - item.Quantity),
                    cancellationToken);

            if (reserved == 0)
                return Result.Failure<(List<OrderItem>, decimal)>(ProductErrors.NotEnoughQuantity);

            var unitPrice = product.EffectivePrice();

            totalPrice += unitPrice * item.Quantity;
            items.Add(new OrderItem
            {
                ProductId = product.Id,
                Quantity = item.Quantity,
                ItemPrice = unitPrice
            });
        }

        return Result.Success((items, totalPrice));
    }
}
