# Command Slice Templates

Files go in `src/Bookify.Application/{Feature}/{UseCase}/`. Replace `{Feature}` (plural, e.g. `Bookings`), `{Entity}` (e.g. `Booking`), and the use-case names throughout.

Messaging style: project-owned `ICommand`/`ICommandHandler` with no MediatR base types. Handlers are discovered by Scrutor and wrapped by the validation/logging decorators.

`Result`/`Result<T>` are C# 15 unions: return the `Error` or the value directly (`return BookingErrors.NotFound;`, `return booking.Id;`, `return Success.Value;`) and pattern-match a nested `Result` with `if (result is Error error)`. Never use `Result.Failure`, `Result.Success`, `.IsFailure`, or `.Error`.

## Command

Void command (no response body):

```csharp
using Bookify.Application.Abstractions.Messaging;

namespace Bookify.Application.Bookings.CancelBooking;

public sealed record CancelBookingCommand(Guid BookingId) : ICommand;
```

Command returning a value:

```csharp
public sealed record ReserveBookingCommand(
    Guid ApartmentId,
    Guid UserId,
    DateOnly StartDate,
    DateOnly EndDate) : ICommand<Guid>;
```

Use a positional record. Use a class with `init` properties only when the command has many optional fields and the controller binds a body directly.

## Validator

Only when the command carries user-supplied shape that FluentValidation can check without the database. Internal; auto-registered by `AddValidatorsFromAssembly` and run by the validation decorator around command handlers.

```csharp
using FluentValidation;

namespace Bookify.Application.Bookings.ReserveBooking;

internal sealed class ReserveBookingCommandValidator : AbstractValidator<ReserveBookingCommand>
{
    public ReserveBookingCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();

        RuleFor(c => c.ApartmentId).NotEmpty();

        RuleFor(c => c.StartDate).LessThan(c => c.EndDate);
    }
}
```

Do not put ownership, existence, or state-transition rules here — those belong in the handler/domain and must return a `{Feature}Errors` value.

## Handler

`internal sealed`, explicit constructor, `_camelCase` fields. Load through a repository, apply domain rules, save through `IUnitOfWork`, return `Result`.

```csharp
using Bookify.Application.Abstractions.Caching;
using Bookify.Application.Abstractions.Clock;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;

namespace Bookify.Application.Bookings.CancelBooking;

internal sealed class CancelBookingCommandHandler : ICommandHandler<CancelBookingCommand>
{
    private readonly IBookingRepository _bookingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ICacheService _cacheService;

    public CancelBookingCommandHandler(
        IBookingRepository bookingRepository,
        IUnitOfWork unitOfWork,
        IDateTimeProvider dateTimeProvider,
        ICacheService cacheService)
    {
        _bookingRepository = bookingRepository;
        _unitOfWork = unitOfWork;
        _dateTimeProvider = dateTimeProvider;
        _cacheService = cacheService;
    }

    public async Task<Result> Handle(
        CancelBookingCommand request,
        CancellationToken cancellationToken)
    {
        Booking? booking = await _bookingRepository.GetByIdAsync(
            request.BookingId,
            cancellationToken);

        if (booking is null)
        {
            return BookingErrors.NotFound;
        }

        Result result = booking.Cancel(_dateTimeProvider.UtcNow);

        if (result is Error error)
        {
            return error;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _cacheService.RemoveAsync($"bookings-{booking.Id}", cancellationToken);

        return Success.Value;
    }
}
```

Returning handlers use `ICommandHandler<TCommand, TResponse>` and return the value directly — `Result<T>` has an implicit conversion:

```csharp
internal sealed class ReserveBookingCommandHandler : ICommandHandler<ReserveBookingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(
        ReserveBookingCommand request,
        CancellationToken cancellationToken)
    {
        // ... load, validate, create the aggregate

        _bookingRepository.Add(booking);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return booking.Id;
    }
}
```

Notes:

- **Ownership/authorization:** for user-owned data, compare `IUserContext.UserId` with the loaded aggregate (or query by it) and return the feature's `NotFound`/`Unauthorized` error. Never trust an id from the body for identity.
- **Concurrency:** catch `ConcurrencyException` around `SaveChangesAsync` only when the domain maps it to a meaningful outcome (see `ReserveBookingCommandHandler`).
- **Cache invalidation:** inject `ICacheService` and call `RemoveAsync` after a successful save for every affected key.
- Do not call `DbContext`, `ISqlConnectionFactory`, or `IPublisher` here.

## Domain additions (only if missing)

Error catalog in `src/Bookify.Domain/{Feature}/{Entity}Errors.cs`:

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Domain.Bookings;

public static class BookingErrors
{
    public static readonly Error NotFound = new(
        "Booking.NotFound",
        "The booking with the specified identifier was not found");
}
```

Domain event, one record per file under `Domain/{Feature}/Events/`:

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Domain.Bookings.Events;

public sealed record BookingCancelledDomainEvent(Guid BookingId) : IDomainEvent;
```

Raise it inside the aggregate; `ApplicationDbContext` writes it to the outbox. The outbox job later dispatches it through `IDomainEventsDispatcher`. An optional handler in the use-case folder:

```csharp
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings.Events;

namespace Bookify.Application.Bookings.CancelBooking;

internal sealed class BookingCancelledDomainEventHandler
    : IDomainEventHandler<BookingCancelledDomainEvent>
{
    public Task Handle(
        BookingCancelledDomainEvent domainEvent,
        CancellationToken cancellationToken)
    {
        // Notifications, projections, emails. Runs outside the original transaction.
        return Task.CompletedTask;
    }
}
```

Handlers are `internal sealed` and implement `IDomainEventHandler<TEvent>`; Scrutor registers them by assembly scan.

## Error naming

Bookify codes are `"{FeatureSingular}.{Reason}"` (for example `Booking.NotFound`, `Review.NotEligible`). Keep the catalog's style: `static readonly Error` for singletons, a static factory when the message needs an id.
