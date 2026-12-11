using Microsoft.Extensions.Options;

namespace e_commerce.Tests;

public class JwtProviderTests
{
    private const string Key = "a-test-signing-key-that-is-long-enough-1234";

    private static JwtOptions Options(int expiryMinutes) => new()
    {
        Key = Key,
        Issuer = "EcommerceApp",
        Audience = "EcommerceApp users",
        ExpiryMinutes = expiryMinutes
    };

    private static ApplicationUser User() => new()
    {
        Id = "user-1",
        Email = "someone@test.local",
        FirstName = "Some",
        LastName = "One"
    };

    [Fact]
    public void An_expired_access_token_still_identifies_the_user_so_the_session_can_be_refreshed()
    {
        // The refresh endpoint is authenticated by the refresh token; the access token
        // only has to say who the caller is, even after it has expired.
        var provider = new JwtProvider(Microsoft.Extensions.Options.Options.Create(Options(-5)));

        var (token, _) = provider.GenerateToken(User(), [DefaultRoles.Customer], []);

        Assert.Equal("user-1", provider.ValidateToken(token));
    }

    [Fact]
    public void A_token_signed_with_another_key_is_rejected()
    {
        var issuer = new JwtProvider(Microsoft.Extensions.Options.Options.Create(Options(30)));
        var (token, _) = issuer.GenerateToken(User(), [DefaultRoles.Customer], []);

        var otherKey = new JwtProvider(Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Key = "a-different-signing-key-that-is-long-enough",
            Issuer = "EcommerceApp",
            Audience = "EcommerceApp users",
            ExpiryMinutes = 30
        }));

        Assert.Null(otherKey.ValidateToken(token));
    }

    [Fact]
    public void A_garbage_token_is_rejected_instead_of_throwing()
    {
        var provider = new JwtProvider(Microsoft.Extensions.Options.Options.Create(Options(30)));

        Assert.Null(provider.ValidateToken("not-a-token"));
    }
}
