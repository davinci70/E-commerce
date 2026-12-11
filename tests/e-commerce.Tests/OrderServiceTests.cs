namespace e_commerce.Tests;

public class OrderServiceTests
{
    private static OrderService CreateService(ApplicationDbContext context, FakePaymentService? paymentService = null) =>
        new(context, paymentService ?? new FakePaymentService(), NullLogger<OrderService>.Instance);

    [Fact]
    public async Task Placing_an_order_reserves_stock_and_charges_the_discounted_price()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, price: 100m, discount: 25m, stock: 5);

        var result = await CreateService(context).AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal(150m, result.Value.TotalPrice);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(3, product.StockQuantity);
    }

    [Fact]
    public async Task An_order_that_exceeds_the_stock_is_rejected_and_reserves_nothing()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 1);

        var result = await CreateService(context).AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        Assert.True(result.IsFailure);
        Assert.Equal(ProductErrors.NotEnoughQuantity.Code, result.Error.Code);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(1, product.StockQuantity);
        Assert.False(await context.Orders.AnyAsync());
    }

    [Fact]
    public async Task An_order_cannot_be_shipped_to_another_customers_address()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context);

        var result = await CreateService(context).AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.OtherAddressId, [new OrderItemRequest(catalog.ProductId, 1)]));

        Assert.True(result.IsFailure);
        Assert.Equal(AddressErrors.NonRelatedAddress.Code, result.Error.Code);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(5, product.StockQuantity);
    }

    [Fact]
    public async Task An_order_is_invisible_to_another_customer_but_visible_to_an_admin()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context);
        var service = CreateService(context);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 1)]));

        var asAnotherCustomer = await service.GetByIdAsync(created.Value.Id, catalog.OtherUserId, isAdmin: false);
        Assert.True(asAnotherCustomer.IsFailure);
        Assert.Equal(OrderErrors.NotFound.Code, asAnotherCustomer.Error.Code);

        var asAdmin = await service.GetByIdAsync(created.Value.Id, catalog.OtherUserId, isAdmin: true);
        Assert.True(asAdmin.IsSuccess);
    }

    [Fact]
    public async Task A_pending_order_cannot_jump_straight_to_delivered()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context);
        var service = CreateService(context);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 1)]));

        var result = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: true, OrderStatus.enOrderStatus.Delivered);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderErrors.InvalidStatusTransition.Code, result.Error.Code);
    }

    [Fact]
    public async Task Cancelling_an_order_returns_the_reserved_stock()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 5);
        var service = CreateService(context);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        var result = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: false, OrderStatus.enOrderStatus.Cancelled);

        Assert.True(result.IsSuccess, result.Error.Description);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(5, product.StockQuantity);
    }

    [Fact]
    public async Task Placing_an_order_empties_the_cart_it_came_from()
    {
        using var db = new SqliteTestDb();
        await using var seedContext = db.CreateContext();
        var catalog = await TestData.SeedAsync(seedContext);

        await using var context = db.CreateContext(catalog.UserId);

        await new CartService(context).AddAsync(catalog.UserId, new CartRequest(catalog.ProductId, 1));
        Assert.True(await context.CartItems.AnyAsync());

        var result = await CreateService(context).AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 1)]));

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.False(await context.CartItems.AnyAsync());
        Assert.False(await context.Carts.AnyAsync());
    }

    [Fact]
    public async Task Cancelling_a_paid_order_gives_the_money_back()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 5);
        var payments = new FakePaymentService();
        var service = CreateService(context, payments);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        context.Payments.Add(new Payment
        {
            OrderId = created.Value.Id,
            Amount = created.Value.TotalPrice,
            Provider = "Stripe",
            IsPaid = true
        });

        await context.SaveChangesAsync();

        var result = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: false, OrderStatus.enOrderStatus.Cancelled);

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal([created.Value.Id], payments.RefundedOrders);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(5, product.StockQuantity);
    }

    [Fact]
    public async Task A_refund_that_fails_leaves_the_order_and_the_stock_as_they_were()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 5);
        var service = CreateService(context, new FakePaymentService { RefundSucceeds = false });

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        context.Payments.Add(new Payment
        {
            OrderId = created.Value.Id,
            Amount = created.Value.TotalPrice,
            Provider = "Stripe",
            IsPaid = true
        });

        await context.SaveChangesAsync();

        var result = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: false, OrderStatus.enOrderStatus.Cancelled);

        Assert.True(result.IsFailure);
        Assert.Equal(PaymentErrors.RefundFailed.Code, result.Error.Code);

        var order = await context.Orders.AsNoTracking().SingleAsync();
        Assert.Equal(OrderStatus.enOrderStatus.Pending, order.Status);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(3, product.StockQuantity);
    }

    [Fact]
    public async Task Cancelling_the_same_order_twice_releases_the_stock_only_once()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 5);
        var service = CreateService(context);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 2)]));

        var first = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: false, OrderStatus.enOrderStatus.Cancelled);

        var second = await service.UpdateStatusAsync(
            created.Value.Id, catalog.UserId, isAdmin: false, OrderStatus.enOrderStatus.Cancelled);

        Assert.True(first.IsSuccess, first.Error.Description);

        // Whichever way the repeat reports, the stock must have moved once.
        Assert.Equal(5, (await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId)).StockQuantity);
        _ = second;

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(5, product.StockQuantity);
    }

    [Fact]
    public async Task A_paid_order_cannot_be_edited()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var catalog = await TestData.SeedAsync(context, stock: 5);
        var service = CreateService(context);

        var created = await service.AddAsync(
            catalog.UserId,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 1)]));

        context.Payments.Add(new Payment
        {
            OrderId = created.Value.Id,
            Amount = created.Value.TotalPrice,
            Provider = "Stripe",
            IsPaid = true
        });

        await context.SaveChangesAsync();

        var result = await service.UpdateAsync(
            created.Value.Id,
            catalog.UserId,
            isAdmin: false,
            new OrderRequest(catalog.AddressId, [new OrderItemRequest(catalog.ProductId, 3)]));

        Assert.True(result.IsFailure);
        Assert.Equal(OrderErrors.PaidOrderCannotBeModified.Code, result.Error.Code);

        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == catalog.ProductId);
        Assert.Equal(4, product.StockQuantity);
    }
}
