namespace e_commerce.Tests;

public class CartServiceTests
{
    [Fact]
    public async Task Adding_an_item_prices_the_cart_with_the_discount()
    {
        using var db = new SqliteTestDb();
        await using var seedContext = db.CreateContext();
        var catalog = await TestData.SeedAsync(seedContext, price: 100m, discount: 25m);

        await using var context = db.CreateContext(catalog.UserId);
        var result = await new CartService(context).AddAsync(catalog.UserId, new CartRequest(catalog.ProductId, 2));

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal(150m, result.Value.TotalPrice);
    }

    [Fact]
    public async Task Removing_the_last_item_empties_the_total()
    {
        using var db = new SqliteTestDb();
        await using var seedContext = db.CreateContext();
        var catalog = await TestData.SeedAsync(seedContext, price: 40m, discount: 0m);

        await using var context = db.CreateContext(catalog.UserId);
        var service = new CartService(context);

        await service.AddAsync(catalog.UserId, new CartRequest(catalog.ProductId, 3));

        var result = await service.RemoveItemAsync(catalog.UserId, catalog.ProductId);

        Assert.True(result.IsSuccess, result.Error.Description);

        var cart = await context.Carts.AsNoTracking().SingleAsync();
        Assert.Equal(0m, cart.TotalPrice);
        Assert.False(await context.CartItems.AnyAsync());
    }
}
