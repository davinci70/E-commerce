# E-Commerce API

A REST backend for an online store, built with ASP.NET Core 9 and Entity Framework Core: catalog, cart, orders, payments through Stripe, reviews, wishlists, and a permission-based admin area.

[![build](https://github.com/davinci70/E-commerce/actions/workflows/ci.yml/badge.svg)](https://github.com/davinci70/E-commerce/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![license](https://img.shields.io/badge/license-MIT-blue)

---

## What it does

- **Accounts** — registration with email confirmation, login, refresh-token rotation, password reset, lockout after failed attempts.
- **Authorization** — roles (`Admin`, `Customer`) plus fine-grained permissions (`orders:read`, `products:add`, …) checked by a custom policy provider, so a role can be granted exactly the permissions it needs at runtime.
- **Catalog** — product types and products with image upload to Cloudinary, discounts, soft delete, search, sorting and pagination. Browsing is anonymous; writes are admin-only.
- **Cart** — one cart per customer, quantities validated against live stock, totals kept in step with the items it holds. Placing an order empties it.
- **Orders** — checkout from a saved address, atomic stock reservation, an explicit status lifecycle (`Pending → Processing → Shipped → Delivered`, or `Cancelled` with the stock returned), and order history scoped to the customer who owns it. A paid order cannot be edited; cancelling it refunds it.
- **Payments** — Stripe PaymentIntents, with a signature-verified and idempotent webhook that marks the order paid. The webhook checks the amount and the currency it actually received before fulfilling anything, an abandoned attempt can be retried instead of locking the order, and cancelling a paid order sends the money back through Stripe.
- **Reviews and wishlists** — per-product reviews and a wishlist per customer.

## Architecture

```
HTTP → Controller → Service → ApplicationDbContext (EF Core) → SQL Server
                        ↘ Result<T> / Error → RFC 7807 problem response
```

| Layer | Location | Responsibility |
|---|---|---|
| Controllers | `Controllers/` | Routing, model binding, mapping results to HTTP |
| Contracts | `Contracts/` | Request/response records and their FluentValidation validators |
| Services | `Services/` | Business rules; every method returns `Result` or `Result<T>` |
| Persistence | `Persistence/` | `ApplicationDbContext`, entity configurations, migrations |
| Entities | `Entities/` | Domain model with audit columns and soft delete |
| Authentication | `Authentication/` | JWT issuing and validation, permission policies |
| Errors | `Errors/` | Typed errors with their HTTP status codes |

**Conventions worth knowing**

- Services never throw for expected failures. They return `Result.Failure(SomeErrors.SomeCase)`, and `ResultExtensions.ToProblem()` turns that into a problem response carrying the right status code. Unexpected exceptions are caught once, logged, and returned as a 500 by `GlobalExceptionHandler`.
- Every list endpoint takes `RequestFilters` (page number, page size, search, sort column, sort direction). Sort columns are whitelisted per endpoint, so a query string cannot inject a dynamic LINQ expression.
- Writes are audited: `CreatedById`, `CreatedOn`, `UpdatedById` and `UpdatedOn` are filled by `ApplicationDbContext.SaveChangesAsync`, for the entities that map those columns.
- Stock is reserved with a conditional `UPDATE … WHERE StockQuantity >= quantity`, so two concurrent checkouts cannot both take the last unit. Cancelling moves the status with a conditional `UPDATE … WHERE Status = <the status that was read>`, so a second cancel loses the race instead of returning the stock twice.

## Tech stack

| | |
|---|---|
| Runtime | .NET 9, ASP.NET Core |
| Data | EF Core 9, SQL Server, code-first migrations |
| Identity | ASP.NET Identity + JWT bearer, refresh tokens, permission policies |
| Validation | FluentValidation (auto-validated on model binding) |
| Mapping | Mapster projections (queries project straight to DTOs) |
| Integrations | Stripe (payments), Cloudinary (images), MailKit (email) |
| Docs | OpenAPI + Swagger UI |
| Tests | xUnit with EF Core on SQLite in memory |

## Getting started

**Prerequisites:** .NET 9 SDK, SQL Server (LocalDB is enough on Windows). Cloudinary, Stripe and SMTP are optional: the API starts and the account endpoints work without them, and only the features that need them fail (an image upload, a payment, an email).

```bash
git clone https://github.com/davinci70/E-commerce.git
cd E-commerce
```

Secrets are not in the repository. Supply them with user-secrets (the mail settings are only needed if you want the confirmation and reset emails to actually go out):

```bash
dotnet user-secrets set "Jwt:Key" "<random string, at least 32 characters>"
dotnet user-secrets set "Cloudinary:CloudName" "<cloud name>"
dotnet user-secrets set "Cloudinary:ApiKey" "<api key>"
dotnet user-secrets set "Cloudinary:ApiSecret" "<api secret>"
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
dotnet user-secrets set "Stripe:PublishableKey" "pk_test_..."
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."
dotnet user-secrets set "MailSettings:Host" "smtp.ethereal.email"
dotnet user-secrets set "MailSettings:Mail" "<mailbox>"
dotnet user-secrets set "MailSettings:Password" "<password>"
dotnet user-secrets set "MailSettings:Port" "587"
dotnet user-secrets set "ClientBaseUrl" "https://localhost:7167"
```

Create the database and run:

```bash
dotnet tool restore
dotnet ef database update
dotnet run
```

Swagger UI: <https://localhost:7167/swagger>

The seed creates the `Admin` and `Customer` roles with their permissions, and an admin account (`admin@ecommerce.com`) whose password hash is fixed in `Abstractions/Consts/DefaultUser.cs`. It is a development account: change the hash (or the password) before this runs anywhere real.

### Configuration reference

| Key | Purpose |
|---|---|
| `ConnectionStrings:DefaultConnection` | SQL Server connection string (LocalDB in `appsettings.Development.json`) |
| `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience`, `Jwt:ExpiryMinutes` | Access token signing and lifetime |
| `AllowedOrigins` | Origins allowed by CORS; empty means same-origin only |
| `ClientBaseUrl` | Base URL used in confirmation and reset links |
| `Cloudinary:*` | Image storage |
| `Stripe:*` | Payment keys and the webhook signing secret |
| `MailSettings:*` | SMTP server used for confirmation and reset emails |

## API overview

| Area | Routes | Access |
|---|---|---|
| Health | `GET /health` | Anonymous, no database access |
| Auth | `POST /api/auth`, `/refresh`, `/revoke-refresh-token`, `/register`, `/confirm-email`, `/resend-confirmation-email`, `/forget-password`, `/reset-password` | Anonymous, rate limited to 10 requests per minute per client address |
| Account | `GET /api/account`, `PUT /api/account/info`, `PUT /api/account/change-password` | Signed in |
| Catalog | `GET /api/product`, `/api/product/{id}`, `/api/product/ProductType/{id}`, `GET /api/producttypes` | Anonymous |
| Catalog admin | `POST/PUT /api/product`, `POST/PUT/DELETE /api/producttypes` | Admin |
| Cart | `GET /api/cart/customer-cart`, `POST /api/cart`, `DELETE /api/cart/{productId}`, `DELETE /api/cart` | Customer permission |
| Orders | `POST /api/order`, `GET /api/order/customer-orders`, `GET /api/order/{id}`, `PUT /api/order/{id}`, `PUT /api/order/{id}/status` | Owner only; `status` may only move along the lifecycle |
| Orders admin | `GET /api/order`, `POST /api/order/add-by-admin/{userId}`, `PUT /api/order/update-by-admin/{id}/userId/{userId}` | Admin |
| Payments | `POST /api/payment/{orderId}` | Owner; returns the Stripe client secret |
| Payments | `POST /api/payment/webhook` | Anonymous, verified by the `Stripe-Signature` header |
| Reviews | `GET /api/review/{id}`, `GET /api/review/{productId}/product-reviews` | Anonymous |
| Reviews | `POST/PUT/DELETE /api/review`, `GET /api/review/customer-reviews` | Customer permission |
| Addresses | `GET /api/addresses/current-user`, `GET /api/addresses/{id}`, `POST /api/addresses`, `PUT /api/addresses/{id}` | Owner, or admin |
| Wishlist | `GET /api/wishlist/customer-wishlist`, `POST /api/wishlist`, `DELETE /api/wishlist/{productId}` | Customer permission |
| Users, roles | `/api/users`, `/api/roles` | Admin |

## Tests

```bash
dotnet test
```

Two layers, 30 tests:

- **Service tests** run against SQLite in memory, so transactions, conditional updates and foreign keys behave as they do in production. They cover stock reservation and discounted pricing, rejection when stock runs out, ordering to another customer's address, order visibility for customers versus admins, illegal status transitions, restocking on cancel, the cart being emptied by an order, the refund that a cancel triggers and the cancel that is refused when the refund fails, a paid order being uneditable, address visibility, cart totals, refresh-token handling, the HTTP status of a failed result, and the Cloudinary public id parsing.
- **API tests** start the real application through `WebApplicationFactory` and talk to it over HTTP, so routing, the JWT pipeline, the permission policies, the rate limiter, validation and the problem-details responses are all exercised: the app boots and answers `/health`, serves its OpenAPI document, refuses anonymous callers, keeps a customer out of admin routes, registers a new account, and signs in, refreshes and revokes a session.

## Roadmap

- `docker compose up` for the API and the database.
- Product search with full-text indexing instead of `LIKE`.
- Refresh tokens bound to a device, with reuse detection.

## License

MIT — see [LICENSE](LICENSE).
