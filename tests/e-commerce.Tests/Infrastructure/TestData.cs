namespace e_commerce.Tests.Infrastructure;

internal sealed record SeededCatalog(
    string UserId,
    string OtherUserId,
    int AddressId,
    int OtherAddressId,
    int ProductTypeId,
    int ProductId);

internal static class TestData
{
    public static async Task<SeededCatalog> SeedAsync(
        ApplicationDbContext context,
        decimal price = 100m,
        decimal discount = 0m,
        int stock = 5)
    {
        var user = CreateUser("primary");
        var otherUser = CreateUser("other");

        context.Users.AddRange(user, otherUser);

        var productType = new ProductType
        {
            Title = "Shoes",
            ImageUrl = "https://res.cloudinary.com/demo/image/upload/v1/types/shoes.jpg",
            CreatedById = user.Id
        };

        context.ProductTypes.Add(productType);

        var product = new Product
        {
            Name = "Running shoe",
            Description = "A shoe",
            SmallDescription = "Shoe",
            Price = price,
            Discount = discount,
            StockQuantity = stock,
            ProductType = productType,
            CreatedById = user.Id
        };

        context.Products.Add(product);

        var address = new Address
        {
            UserId = user.Id,
            Street = "1 Main street",
            City = "Cairo",
            State = "Cairo",
            PostalCode = "11511"
        };

        var otherAddress = new Address
        {
            UserId = otherUser.Id,
            Street = "2 Other street",
            City = "Cairo",
            State = "Cairo",
            PostalCode = "11511"
        };

        context.Addresses.AddRange(address, otherAddress);

        await context.SaveChangesAsync();

        return new SeededCatalog(
            user.Id,
            otherUser.Id,
            address.Id,
            otherAddress.Id,
            productType.Id,
            product.Id);
    }

    private static ApplicationUser CreateUser(string prefix)
    {
        var id = Guid.NewGuid().ToString();

        return new ApplicationUser
        {
            Id = id,
            UserName = $"{prefix}-{id}@test.local",
            NormalizedUserName = $"{prefix}-{id}@test.local".ToUpperInvariant(),
            Email = $"{prefix}-{id}@test.local",
            NormalizedEmail = $"{prefix}-{id}@test.local".ToUpperInvariant(),
            FirstName = "Test",
            LastName = "User",
            EmailConfirmed = true
        };
    }
}
