using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using System.Reflection;

namespace e_commerce.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, IHttpContextAccessor httpContextAccessor) :
    IdentityDbContext<ApplicationUser, ApplicationRole, string>(options)
{
    private readonly IHttpContextAccessor _httpContextAccessor = httpContextAccessor;

    public DbSet<Product> Products { get; private set; }
    public DbSet<ProductType> ProductTypes { get; set; }
    public DbSet<ProductImage> ProductImages { get; set; }
    public DbSet<Address> Addresses { get; set; }
    public DbSet<Cart> Carts { get; set; }
    public DbSet<CartItem> CartItems { get; set; }
    public DbSet<Order> Orders { get; set; }
    public DbSet<OrderItem> OrderItems { get; set; }
    public DbSet<Payment> Payments { get; set; }
    public DbSet<Review> Reviews { get; set; }
    public DbSet<Wishlist> Wishlists { get; set; }
    public DbSet<WishlistItem> WishlistItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // SQL Server keeps its GETDATE() default; other providers (the test project
        // runs on SQLite) get the portable equivalent so the model can be created.
        modelBuilder.Entity<ApplicationUser>()
            .Property(user => user.CreatedOn)
            .HasDefaultValueSql(Database.IsSqlServer() ? "GETDATE()" : "CURRENT_TIMESTAMP");

        base.OnModelCreating(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker.Entries<AuditableEntity>();

        foreach (var entityEntry in entries)
        {
            var currentUserId = _httpContextAccessor.HttpContext?.User.GetUserId();

            if (entityEntry.State == EntityState.Added)
            {
                // A few entities opt out of the audit columns, and asking the tracker
                // for a property that is not mapped throws, so check first.
                if (entityEntry.Metadata.FindProperty(nameof(AuditableEntity.CreatedById)) is null)
                    continue;

                var createdByProperty = entityEntry.Property(x => x.CreatedById);

                // Only stamp the user when there is one. Background work and seeding
                // run without a request, and writing null there broke the column.
                if (string.IsNullOrEmpty((string?)createdByProperty.CurrentValue) &&
                    !string.IsNullOrEmpty(currentUserId))
                {
                    createdByProperty.CurrentValue = currentUserId;
                }
            }
            else if (entityEntry.State == EntityState.Modified)
            {
                if (!string.IsNullOrEmpty(currentUserId) &&
                    entityEntry.Properties.Any(p => p.Metadata.Name == nameof(AuditableEntity.UpdatedById)))
                {
                    entityEntry.Property(x => x.UpdatedById).CurrentValue = currentUserId;
                }

                if (entityEntry.Properties.Any(p => p.Metadata.Name == nameof(AuditableEntity.UpdatedOn)))
                    entityEntry.Property(x => x.UpdatedOn).CurrentValue = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
