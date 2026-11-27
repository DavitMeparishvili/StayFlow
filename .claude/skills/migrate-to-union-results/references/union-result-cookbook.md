# Union result cookbook

Verified against the .NET 11 SDK `11.0.100` (C# 15) in a scratch project. Do not apply any of this until Bookify targets `net11.0` and `/migrate-off-mediatr` has landed.

## Result.cs

```csharp
namespace Bookify.Domain.Abstractions;

public readonly record struct Success
{
    public static Success Value => default;
}

public union Result(Success, Error) : IEquatable<Result>
{
    public bool Equals(Result other) => Equals(Value, other.Value);

    public override bool Equals(object? obj) => obj is Result other && Equals(other);

    public override int GetHashCode() => Value?.GetHashCode() ?? 0;

    public static bool operator ==(Result left, Result right) => left.Equals(right);

    public static bool operator !=(Result left, Result right) => !left.Equals(right);
}

public union Result<T>(T, Error) : IEquatable<Result<T>>
{
    public bool Equals(Result<T> other) => Equals(Value, other.Value);

    public override bool Equals(object? obj) => obj is Result<T> other && Equals(other);

    public override int GetHashCode() => Value?.GetHashCode() ?? 0;

    public static bool operator ==(Result<T> left, Result<T> right) => left.Equals(right);

    public static bool operator !=(Result<T> left, Result<T> right) => !left.Equals(right);
}
```

`Error` stays as it is:

```csharp
public record Error(string Code, string Name)
{
    public static readonly Error None = new(string.Empty, string.Empty);

    public static readonly Error NullValue = new("Error.NullValue", "Null value was provided");
}
```

## Value-returning command

`ReserveBookingCommandHandler`:

```csharp
public async Task<Result<Guid>> Handle(
    ReserveBookingCommand request,
    CancellationToken cancellationToken)
{
    User? user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);

    if (user is null)
    {
        return UserErrors.NotFound;
    }

    Apartment? apartment = await _apartmentRepository.GetByIdAsync(
        request.ApartmentId,
        cancellationToken);

    if (apartment is null)
    {
        return ApartmentErrors.NotFound;
    }

    var duration = DateRange.Create(request.StartDate, request.EndDate);

    if (await _bookingRepository.IsOverlappingAsync(apartment, duration, cancellationToken))
    {
        return BookingErrors.Overlap;
    }

    try
    {
        var booking = Booking.Reserve(
            apartment,
            user.Id,
            duration,
            _dateTimeProvider.UtcNow,
            _pricingService);

        _bookingRepository.Add(booking);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return booking.Id;
    }
    catch (ConcurrencyException)
    {
        return BookingErrors.Overlap;
    }
}
```

## Void command

`ConfirmBookingCommandHandler`:

```csharp
public async Task<Result> Handle(
    ConfirmBookingCommand request,
    CancellationToken cancellationToken)
{
    Booking? booking = await _bookingRepository.GetByIdAsync(
        request.BookingId,
        cancellationToken);

    if (booking is null)
    {
        return BookingErrors.NotFound;
    }

    Result result = booking.Confirm(_dateTimeProvider.UtcNow);

    if (result is Error error)
    {
        return error;
    }

    await _unitOfWork.SaveChangesAsync(cancellationToken);

    return Success.Value;
}
```

## Query

`GetBookingQueryHandler`:

```csharp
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
```

## Domain method

`Booking.Confirm`:

```csharp
public Result Confirm(DateTime utcNow)
{
    if (Status != BookingStatus.Reserved)
    {
        return BookingErrors.NotReserved;
    }

    Status = BookingStatus.Confirmed;
    ConfirmedOnUtc = utcNow;

    RaiseDomainEvent(new BookingConfirmedDomainEvent(Id));

    return Success.Value;
}
```

`Rating.Create`:

```csharp
public static Result<Rating> Create(int value)
{
    if (value is < 1 or > 5)
    {
        return Invalid;
    }

    return new Rating(value);
}
```

## Controller (query)

```csharp
[HttpGet("{id}")]
public async Task<IActionResult> GetBooking(Guid id, CancellationToken cancellationToken)
{
    Result<BookingResponse> result = await _getBookingHandler.Handle(
        new GetBookingQuery(id),
        cancellationToken);

    return result switch
    {
        BookingResponse booking => Ok(booking),
        Error error => NotFound(error),
        null => NotFound()
    };
}
```

## Controller (command returning an id)

```csharp
Result<Guid> result = await _reserveBookingHandler.Handle(command, cancellationToken);

return result switch
{
    Guid id => CreatedAtAction(nameof(GetBooking), new { id }, id),
    Error error => BadRequest(error),
    null => BadRequest(Error.NullValue)
};
```

## Controller (void command)

```csharp
Result result = await _cancelBookingHandler.Handle(
    new CancelBookingCommand(id),
    cancellationToken);

return result switch
{
    Success => NoContent(),
    Error error => BadRequest(error),
    null => BadRequest(Error.NullValue)
};
```

## Test helpers

Put these in a helper file in each test project, or link one file from both. The test projects do not share a project reference, so a physical `Bookify.Application.UnitTests/ResultAssertions.cs` cannot be used directly by `Bookify.Application.IntegrationTests`; either copy the small helper or add a linked `<Compile Include="...">` item.

```csharp
using Bookify.Domain.Abstractions;
using Xunit.Sdk;

namespace Bookify.Application.UnitTests;

internal static class ResultAssertions
{
    public static T AssertSuccess<T>(Result<T> result) => result switch
    {
        T value => value,
        Error error => throw new XunitException($"Expected success, got {error.Code}"),
        null => throw new XunitException("Default union result")
    };

    public static Success AssertSuccess(Result result) => result switch
    {
        Success success => success,
        Error error => throw new XunitException($"Expected success, got {error.Code}"),
        null => throw new XunitException("Default union result")
    };

    public static Error AssertFailure<T>(Result<T> result) => result switch
    {
        Error error => error,
        _ => throw new XunitException("Expected failure")
    };

    public static Error AssertFailure(Result result) => result switch
    {
        Error error => error,
        _ => throw new XunitException("Expected failure")
    };
}
```

Usage:

```csharp
Result<Guid> result = await _handler.Handle(command, CancellationToken.None);

Error error = ResultAssertions.AssertFailure(result);
error.Should().Be(UserErrors.NotFound);
```

For a success:

```csharp
Result<Guid> result = await _handler.Handle(command, CancellationToken.None);

Guid bookingId = ResultAssertions.AssertSuccess(result);
bookingId.Should().NotBeEmpty();
```

## Caching decorator

```csharp
using Bookify.Application.Abstractions.Caching;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Bookify.Application.Abstractions.Behaviors;

internal sealed class QueryCachingDecorator<TQuery, TResponse>(
    IQueryHandler<TQuery, TResponse> innerHandler,
    ICacheService cacheService,
    ILogger<QueryCachingDecorator<TQuery, TResponse>> logger)
    : IQueryHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    public async Task<Result<TResponse>> Handle(
        TQuery query,
        CancellationToken cancellationToken)
    {
        if (query is not ICachedQuery cachedQuery)
        {
            return await innerHandler.Handle(query, cancellationToken);
        }

        CachedSuccess<TResponse>? cached = await cacheService.GetAsync<CachedSuccess<TResponse>>(
            cachedQuery.CacheKey,
            cancellationToken);

        if (cached is not null)
        {
            logger.LogInformation("Cache hit for {Query}", typeof(TQuery).Name);

            return cached.Value;
        }

        logger.LogInformation("Cache miss for {Query}", typeof(TQuery).Name);

        Result<TResponse> result = await innerHandler.Handle(query, cancellationToken);

        if (result is TResponse value)
        {
            await cacheService.SetAsync(
                cachedQuery.CacheKey,
                new CachedSuccess<TResponse>(value),
                cachedQuery.Expiration,
                cancellationToken);
        }

        return result;
    }
}

internal sealed record CachedSuccess<T>(T Value);
```

## Why the envelope

On SDK `11.0.100`, serializing a `Result<BookingDto>` union writes the contained object:

```json
{"Id":"...","Name":"Apt"}
```

Deserializing it with `JsonSerializer.Deserialize<Result<BookingDto>>` throws:

```
JsonException: JSON value type 'Object' is ambiguous for union type 'Result`1[BookingDto]'
because multiple case types can use this value type. Specify a custom type classifier to support deserialization.
```

`CachedSuccess<BookingDto>` round-trips normally (`{"Value":{...}}`), and the cached value converts back to `Result<TResponse>` implicitly. If a custom classifier is ever needed, use `JsonSerializerOptions.TypeInfoResolver` with a union-aware `JsonTypeInfo`; the envelope is simpler and keeps the cache contract stable.

## Verified edge cases

| Case | Result |
|---|---|
| `public union Result<T>(T, Error);` | Compiles; generic union. |
| `Result<Guid> ok = Guid.NewGuid();` | Compiles; implicit conversion. |
| `Result<Guid> bad = new Error(...);` | Compiles; implicit conversion. |
| `result switch { Guid id => ..., Error e => ..., null => ... }` | Exhaustive and correct. |
| `default(Result<Guid>)` | `is null` is true; the `null` switch arm matches. |
| `Result<Error>` | CS0457 ambiguous conversion. |
| `Result<object>` with an `Error` | Matches the `Error` arm first; case order matters. Avoid. |
| JSON round-trip of `Result<T>` | Throws `JsonException` (ambiguous). |
| JSON round-trip of `CachedSuccess<T>` | Works. |

## Migration checklist

- [ ] `TargetFramework` is `net11.0`; `dotnet --list-sdks` shows the matching SDK.
- [ ] MediatR is gone (`/migrate-off-mediatr`); no `where TResponse : Result`.
- [ ] `Result.cs` replaced; `Success` added.
- [ ] Domain methods updated.
- [ ] Application handlers updated.
- [ ] Infrastructure `JwtService` updated.
- [ ] Controllers use `switch` with a `null` arm.
- [ ] Tests use `AssertSuccess`/`AssertFailure`.
- [ ] Caching uses `CachedSuccess<T>`; the union is never serialized.
- [ ] `grep` for `Result.Success|Result.Failure|Result.Create|IsFailure|\.Error` is clean.
- [ ] `dotnet build Bookify.sln` and `dotnet test Bookify.sln` pass.
