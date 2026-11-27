# Query Slice Templates

Files go in `src/Bookify.Application/{Feature}/{UseCase}/`. Queries are reads: no validator, no domain events, no `SaveChangesAsync`.

`Result<T>` is a C# 15 union: return the DTO or `{Entity}Errors.NotFound` directly. Never use `Result.Failure<T>`, `.IsFailure`, or `.Error`.

## Query

```csharp
using Bookify.Application.Abstractions.Messaging;

namespace Bookify.Application.Apartments.SearchApartments;

public sealed record SearchApartmentsQuery(
    DateOnly StartDate,
    DateOnly EndDate) : IQuery<IReadOnlyList<ApartmentResponse>>;
```

Cached query:

```csharp
using Bookify.Application.Abstractions.Caching;

namespace Bookify.Application.Bookings.GetBooking;

public sealed record GetBookingQuery(Guid BookingId) : ICachedQuery<BookingResponse>
{
    public string CacheKey => $"bookings-{BookingId}";

    public TimeSpan? Expiration => null;
}
```

Use `ICachedQuery` only for a hot read whose key can be enumerated for invalidation. `QueryCachingDecorator` caches successful results in a `CachedSuccess<T>` envelope (System.Text.Json cannot round-trip a multi-case union) and does not invalidate anything.

## Response DTOs

Live in the same folder. `public sealed class` with `init` properties; Dapper maps snake_case columns to PascalCase names. Nested values are their own DTO.

```csharp
namespace Bookify.Application.Bookings.GetBooking;

public sealed class BookingResponse
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid ApartmentId { get; init; }
    public int Status { get; init; }
    public DateOnly DurationStart { get; init; }
    public DateOnly DurationEnd { get; init; }
    public DateTime CreatedOnUtc { get; init; }
}
```

Each slice owns its DTO; do not share response types across use cases even when they look identical today.

## Handler

`internal sealed`, Dapper via `ISqlConnectionFactory`, parameterized SQL with explicit aliases, ownership check.

```csharp
using System.Data;
using Bookify.Application.Abstractions.Authentication;
using Bookify.Application.Abstractions.Data;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using Dapper;

namespace Bookify.Application.Bookings.GetBooking;

internal sealed class GetBookingQueryHandler
    : IQueryHandler<GetBookingQuery, BookingResponse>
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly IUserContext _userContext;

    public GetBookingQueryHandler(
        ISqlConnectionFactory sqlConnectionFactory,
        IUserContext userContext)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _userContext = userContext;
    }

    public async Task<Result<BookingResponse>> Handle(
        GetBookingQuery request,
        CancellationToken cancellationToken)
    {
        using IDbConnection connection = _sqlConnectionFactory.CreateConnection();

        const string sql = """
            SELECT
                id AS Id,
                apartment_id AS ApartmentId,
                user_id AS UserId,
                status AS Status,
                duration_start AS DurationStart,
                duration_end AS DurationEnd,
                created_on_utc AS CreatedOnUtc
            FROM bookings
            WHERE id = @BookingId
            """;

        BookingResponse? booking = await connection.QueryFirstOrDefaultAsync<BookingResponse>(
            sql,
            new { request.BookingId });

        if (booking is null || booking.UserId != _userContext.UserId)
        {
            return BookingErrors.NotFound;
        }

        return booking;
    }
}
```

Rules:

- Never return domain entities; project with SQL aliases into the slice DTO.
- Parameterize everything (`@BookingId`); never interpolate input.
- A missing row for a single-item query returns `{Entity}Errors.NotFound` directly (the union converts it). A list query returns an empty list.
- Filter user-owned rows by `IUserContext.UserId`; return `NotFound` rather than leaking existence.
- Existing handlers do not pass the token into Dapper. If you need cancellation, use `new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)`.
- Do not use EF Core for reads unless the query genuinely needs change tracking (it normally doesn't).

## Multi-mapping

Use Dapper's multi-mapping for a nested DTO:

```csharp
IEnumerable<ApartmentResponse> apartments = await connection
    .QueryAsync<ApartmentResponse, AddressResponse, ApartmentResponse>(
        sql,
        (apartment, address) =>
        {
            apartment.Address = address;
            return apartment;
        },
        new { request.StartDate, request.EndDate },
        splitOn: "Country");
```

Give the nested DTO's first column a unique alias (`splitOn`) and make the parent property settable (`{ get; set; }`).

## Caching + invalidation

- Cache key: stable and unique to the data (`$"bookings-{bookingId}"`).
- Invalidate in the command that mutates it:

```csharp
await _cacheService.RemoveAsync($"bookings-{booking.Id}", cancellationToken);
```

- If the key cannot be enumerated, do not cache the query.
- `ConfirmBooking`/`CancelBooking` already invalidate `bookings-{id}`; keep new mutating commands consistent with that pattern.
