using Microsoft.Data.Sqlite;
using System.Security.Claims;

namespace e_commerce.Tests.Infrastructure;

/// <summary>
/// A real relational database (SQLite in memory) behind the application's DbContext,
/// so transactions, ExecuteUpdate and foreign keys behave the way they do in
/// production instead of being stubbed out.
/// </summary>
internal sealed class SqliteTestDb : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<ApplicationDbContext> _options;

    public SqliteTestDb()
    {
        MapsterBootstrap.EnsureInitialized();

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    /// <summary>
    /// Creates a context that behaves like a request from <paramref name="userId"/>,
    /// which is how the audit columns get filled.
    /// </summary>
    public ApplicationDbContext CreateContext(string? userId = null)
    {
        var httpContext = new DefaultHttpContext();

        if (userId is not null)
        {
            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test"));
        }

        var accessor = new HttpContextAccessor { HttpContext = httpContext };

        return new ApplicationDbContext(_options, accessor);
    }

    public void Dispose() => _connection.Dispose();
}
