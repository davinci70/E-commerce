using System.Security.Claims;
using e_commerce.Extensions;

namespace e_commerce.Tests;

public class AddressServiceTests
{
    private static AddressService CreateService(ApplicationDbContext context, string userId)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test"));

        return new AddressService(context, new CurrentUser(new HttpContextAccessor { HttpContext = httpContext }));
    }

    [Fact]
    public async Task A_customer_cannot_read_another_customers_address_but_an_admin_can()
    {
        using var db = new SqliteTestDb();
        await using var seedContext = db.CreateContext();
        var catalog = await TestData.SeedAsync(seedContext);

        await using var context = db.CreateContext(catalog.OtherUserId);
        var service = CreateService(context, catalog.OtherUserId);

        var asCustomer = await service.GetAsync(catalog.AddressId, isAdmin: false);
        Assert.True(asCustomer.IsFailure);
        Assert.Equal(AddressErrors.AddressNotFound.Code, asCustomer.Error.Code);

        var asAdmin = await service.GetAsync(catalog.AddressId, isAdmin: true);
        Assert.True(asAdmin.IsSuccess, asAdmin.Error.Description);

        var own = await service.GetAsync(catalog.OtherAddressId, isAdmin: false);
        Assert.True(own.IsSuccess, own.Error.Description);
    }
}
