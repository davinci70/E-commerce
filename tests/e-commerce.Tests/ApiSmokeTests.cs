using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace e_commerce.Tests;

/// <summary>
/// Boots the real application, with the middleware, filters, policies and rate limiter
/// it runs in production, and talks to it over HTTP. The unit tests prove the services;
/// these prove the application starts and answers.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// The application reads its configuration while the host is being built, which is
    /// before any of the factory's hooks run, so the settings it validates at startup
    /// are supplied as environment variables instead.
    /// </summary>
    static ApiFactory()
    {
        Environment.SetEnvironmentVariable("Jwt__Key", "an-integration-test-signing-key-32-chars");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "EcommerceApp");
        Environment.SetEnvironmentVariable("Jwt__Audience", "EcommerceApp users");
        Environment.SetEnvironmentVariable("Jwt__ExpiryMinutes", "30");
        Environment.SetEnvironmentVariable("ClientBaseUrl", "https://localhost");
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "DataSource=:memory:");
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureServices(services =>
        {
            // The API is wired for SQL Server; the tests run the same model on SQLite.
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ApplicationDbContext>();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();

            _connection.Open();

            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_connection));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();

        return host;
    }

    /// <summary>Creates a confirmed customer directly in the database and signs in over HTTP.</summary>
    public async Task<string> SignInAsCustomerAsync(HttpClient client) => (await SignInAsync(client)).AccessToken;

    public async Task<(string AccessToken, string RefreshToken)> SignInAsync(HttpClient client)
    {
        var email = $"customer-{Guid.NewGuid():N}@test.local";
        const string password = "Passw0rd!";

        using (var scope = Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = "Test",
                LastName = "Customer",
                EmailConfirmed = true
            };

            var created = await userManager.CreateAsync(user, password);

            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));

            await userManager.AddToRoleAsync(user, DefaultRoles.Customer);
        }

        var response = await client.PostAsJsonAsync("/api/auth", new { email, password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        return (body.GetProperty("token").GetString()!, body.GetProperty("refreshToken").GetString()!);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _connection.Dispose();
    }
}

public class ApiSmokeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_api_starts_and_answers_its_health_endpoint()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_openapi_document_is_served()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_told_to_sign_in()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/account");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_signed_in_customer_reads_their_profile_and_is_kept_out_of_admin_routes()
    {
        using var client = factory.CreateClient();

        var token = await factory.SignInAsCustomerAsync(client);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var profile = await client.GetAsync("/api/account");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        var adminOnly = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, adminOnly.StatusCode);
    }

    [Fact]
    public async Task Signing_in_and_refreshing_rotates_the_refresh_token()
    {
        using var client = factory.CreateClient();

        var signedIn = await factory.SignInAsync(client);
        var (accessToken, refreshToken) = (signedIn.AccessToken, signedIn.RefreshToken);

        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new { token = accessToken, refreshToken });

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        var body = await refreshed.Content.ReadFromJsonAsync<JsonElement>();
        var newAccessToken = body.GetProperty("token").GetString()!;
        var newRefreshToken = body.GetProperty("refreshToken").GetString()!;

        Assert.NotEqual(refreshToken, newRefreshToken);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/account")).StatusCode);

        // The token that was just used has been revoked and cannot be replayed.
        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { token = accessToken, refreshToken });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    [Fact]
    public async Task Registering_a_new_account_is_accepted()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"new-{Guid.NewGuid():N}@test.local",
            password = "Passw0rd!",
            firstName = "New",
            lastName = "Customer",
            phoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_rejected_request_answers_with_a_problem_document()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth", new { email = "nobody@test.local", password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
