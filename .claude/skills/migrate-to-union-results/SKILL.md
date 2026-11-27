---
name: migrate-to-union-results
description: Use when replacing Bookify's Result/Result<T> class with C# 15 union types on .NET 11, or when a handler, controller, or test should return or consume a union result.
argument-hint: [optional scope, e.g. "all of Bookify" or one feature]
---

# Migrate Bookify to union results

C# 15 (.NET 11) unions model `Result` as a closed set: a success value or an `Error`. The compiler checks exhaustiveness, and pattern matching replaces `IsSuccess` / `Value` / `Error`.

## Preconditions

1. The project must target `net11.0` (C# 15). Check `src/Bookify.Domain/Bookify.Domain.csproj`; if it is still on an older TFM, run `/upgrade-dotnet` first. Union syntax does not compile below C# 15.
2. Run `/migrate-off-mediatr` first. Bookify's `LoggingBehavior` and `QueryCachingBehavior` constrain `where TResponse : Result`; a union is a struct and cannot satisfy that class constraint. The union migration is clean only after those behaviors are decorators.
3. This is a full replacement. For an incremental route, introduce `Outcome<T>` alongside `Result`, migrate slices, then delete the class.

## How unions behave (verified on SDK 11.0.100)

- `public union Result<T>(T, Error);` is a generic union; each case converts implicitly to the union.
- Generated unions are structs with a `Value` property of type `object?`; value-type cases are boxed.
- A type/declaration pattern tests the **contents**: `result switch { T value => ..., Error error => ..., null => ... }`.
- A switch over all case types is exhaustive; add a `null` arm because `default` contains null.
- Unions do not add equality, deconstruction, or `Map`/`Bind`. Bookify adds value equality in the body because `CA1815` requires it; do not add `IsSuccess`/`Map`/`Bind` (unused and unnecessary).
- `Result<Error>` is a compile error (CS0457, ambiguous conversion); `Result<object>` overlaps with the `Error` case. Avoid success types that are `Error` or a base of it.
- System.Text.Json serializes a union by its contents but cannot deserialize a multi-object-case union without a custom classifier (`JsonException: ... ambiguous ...`). Do not cache the union; use the envelope below.

Official docs: [union types](https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/union), [tutorial](https://learn.microsoft.com/dotnet/csharp/whats-new/tutorials/unions), [proposal](https://learn.microsoft.com/dotnet/csharp/language-reference/proposals/csharp-15.0/unions).

## Replace Result.cs

`src/Bookify.Domain/Abstractions/Result.cs`:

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

Keep `Error` unchanged. `Success.Value` is the void-success case. Do not add a `Value` property (the union already has one, typed `object?`), an `Error` property, `IsSuccess`, `Map`, or `Bind`; pattern match. The equality members are required by `CA1815` (generated unions are structs with no synthesized equality) and make `result.Should().Be(error)` work in tests.

## Handler and domain patterns

Value-returning command:

```csharp
public async Task<Result<Guid>> Handle(
    ReserveBookingCommand request,
    CancellationToken cancellationToken)
{
    User? user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);

    if (user is null)
    {
        return UserErrors.NotFound;          // Error -> Result<Guid>
    }

    // ...

    return booking.Id;                       // Guid -> Result<Guid>
}
```

Void command:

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

Query:

```csharp
if (booking is null || booking.UserId != _userContext.UserId)
{
    return BookingErrors.NotFound;
}

return booking; // BookingResponse -> Result<BookingResponse>
```

Domain method:

```csharp
public Result Confirm(DateTime utcNow)
{
    if (Status != BookingStatus.Reserved)
    {
        return BookingErrors.NotReserved;
    }

    // ...

    return Success.Value;
}
```

Inventory the class-era call sites first:

```bash
grep -rn "Result\.\|IsFailure\|\.Error" src test --include="*.cs"
```

`Result.Success()`, `Result.Failure(...)`, `Result.Failure<T>(...)`, `Result.Create`, `.IsFailure`, and `.Error` must all go. `.Value` still compiles on a union but returns `object?` — treat it as a bug and replace it with pattern matching.

## Controller patterns

```csharp
Result<BookingResponse> result = await _getBookingHandler.Handle(
    query,
    cancellationToken);

return result switch
{
    BookingResponse booking => Ok(booking),
    Error error => NotFound(error),
    null => NotFound()
};
```

Void command:

```csharp
return result switch
{
    Success => NoContent(),
    Error error => BadRequest(error),
    null => BadRequest(Error.NullValue)
};
```

Keep the HTTP mapping the controller uses today; `Error` has no status type. The `null` arm handles a default/uninitialized union; never omit it at a boundary.

## Caching

Do not serialize the union. The Redis `ICacheService` uses System.Text.Json; union deserialization with two object case types throws. Cache a successful-value envelope:

```csharp
internal sealed record CachedSuccess<T>(T Value);
```

In `QueryCachingDecorator` (post-MediatR):

```csharp
CachedSuccess<TResponse>? cached = await _cacheService.GetAsync<CachedSuccess<TResponse>>(
    cachedQuery.CacheKey,
    cancellationToken);

if (cached is not null)
{
    return cached.Value; // TResponse -> Result<TResponse>
}

Result<TResponse> result = await _innerHandler.Handle(query, cancellationToken);

if (result is TResponse value)
{
    await _cacheService.SetAsync(
        cachedQuery.CacheKey,
        new CachedSuccess<TResponse>(value),
        cachedQuery.Expiration,
        cancellationToken);
}

return result;
```

Failures are not cached, matching today. While here, add the missing `ICacheService.RemoveAsync` invalidation for `bookings-{id}` in `ConfirmBooking`/`CancelBooking`.

## Test patterns

```csharp
private static T AssertSuccess<T>(Result<T> result) => result switch
{
    T value => value,
    Error error => throw new XunitException($"Expected success, got {error.Code}"),
    null => throw new XunitException("Default union result")
};

private static Error AssertFailure<T>(Result<T> result) => result switch
{
    Error error => error,
    _ => throw new XunitException("Expected failure")
};
```

- Assert errors with `error.Should().Be(BookingErrors.NotFound)`; `Error` stays a record.
- Never use `result.Error`; the union has no `Error` property.
- The union has no `IsSuccess`; pattern-match through the `AssertSuccess` / `AssertFailure` helpers.
- Update the existing call sites: `ReserveBookingTests`, `ConfirmBookingTests`, `GetBookingTests`, `SearchApartmentsTests`.

## Migration order

1. Confirm `net11.0` and MediatR removed.
2. Replace `Result.cs`.
3. Build; fix Domain first (`Booking`, `Rating`, `Review`), then Application handlers, then Infrastructure (`JwtService`), then controllers, then tests.
4. Update caching.
5. Remove class-era APIs and helpers.
6. `dotnet build Bookify.sln` / `dotnet test Bookify.sln`.
7. Update `CLAUDE.md`, `add-feature`, `add-entity`, `add-tests`, `ca-review`, and the reviewer agent to the union patterns.

## Pitfalls

- `default(Result<T>)` contains null; add `null` arms and never return `default`.
- Do not return `null` as a success value; return the feature's `NotFound`/`Error` case instead, otherwise null and default are indistinguishable.
- Value-type success cases are boxed in generated unions; use a custom `[Union]` type with `TryGetValue` or keep the class if a hot path measures it.
- `Result<Error>` is CS0457; `Result<object>` overlaps; avoid.
- Ambiguous union conversions when a value converts to two cases; avoid overlapping case types.
- Nullability warnings: add `null` arms when a case type is nullable.
- No equality/deconstruction; pattern match.
- Union bodies cannot have instance fields, auto-properties, or field-like events; computed members/methods are fine.
- JSON: see caching; a custom type classifier is possible but unnecessary here.
- `Result` and `Result<T>` are structs; don't store them in `object`/nullable assumptions.

## Verification

```bash
grep -rn "Result\.\|IsFailure\|\.Error" src test --include="*.cs"
dotnet build Bookify.sln
dotnet test Bookify.sln   # Docker
```

- Success, domain failure, validation failure, and default/null behavior at each boundary.
- A cache hit returns `CachedSuccess<T>` and reconstructs the union.
- Controllers still return the same status codes.

Full code cookbook: [references/union-result-cookbook.md](references/union-result-cookbook.md).
