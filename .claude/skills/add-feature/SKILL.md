---
name: add-feature
description: Use when adding a feature, use case, command, query, handler, validator, or API endpoint to Bookify. Covers the Application slice, controller action, domain-event wiring, caching, and tests.
argument-hint: <feature description, e.g. "cancel a booking" or "list available apartments">
---

# Add a Feature (Vertical Slice)

Bookify uses CQRS with one folder per use case. Writes go through the Domain and repositories; reads go through Dapper.

## Prerequisite: messaging

MediatR is no longer free and has been removed from Bookify (`/migrate-off-mediatr`). These templates use the current style: project-owned handlers resolved directly, Scrutor decorators for validation/logging/caching, and `IDomainEventHandler<T>` for events. Never add MediatR types or packages.

## Prerequisite: union results

`Result`/`Result<T>` are C# 15 unions (`Success`/`Error`, `T`/`Error`). Return `Error`/values directly, pattern-match with a `null` arm in controllers and tests, and never use `Result.Failure`, `Result.Success`, `.IsFailure`, or `.Error`. The union's `Value` is `object?`; use pattern matching instead. See `/migrate-to-union-results` for the verified patterns.

## Workflow

1. **Classify.** A state change is a **command** (`ICommand` or `ICommand<TResponse>`). A read is a **query** (`IQuery<TResponse>`, or `ICachedQuery<TResponse>` when it should be cached). Derive names from the repo: `CancelBookingCommand`, `SearchApartmentsQuery`.
2. **Check the Domain.** If the entity, value object, error, domain event, or repository doesn't exist, run `/add-entity` first. If the aggregate exists but the command adds persisted state (a new property/column), add a Domain method + private-set property, update its EF configuration, and create a migration with `/add-migration` as part of this change. Business rules belong in the Domain, not the handler.
3. **Create the Application slice** in `src/Bookify.Application/{Feature}/{UseCase}/`:
   - command or query record
   - handler (`internal sealed`, `ICommandHandler<...>` / `IQueryHandler<...>`, explicit constructor)
   - validator for commands with user-supplied shape (internal, `AbstractValidator<T>`)
   - response DTO for queries (`public sealed class` with `init` properties; Dapper maps by name)
   - domain-event handler only when reacting to an event (`IDomainEventHandler<T>`)
   Templates: [references/command-slice.md](references/command-slice.md) and [references/query-slice.md](references/query-slice.md).
4. **Add the controller action** in `src/Bookify.Api/Controllers/{Feature}/` — extend the existing controller when the feature already has one; otherwise create `{Feature}Controller`. The controller receives the specific `ICommandHandler<...>` / `IQueryHandler<...>` interfaces in its constructor. Put request body records next to the controller, and give each one a sibling `{Request}Extensions.ToCommand()` mapping. Template: [references/controller.md](references/controller.md).
5. **Write tests** — unit for every branch, validator tests where a validator exists, integration through the resolved handler (`GetHandler<T>()`), functional over HTTP for auth/error translation, and domain tests when rules or events changed. Templates: [references/tests.md](references/tests.md); use `/add-tests` to backfill.
6. **If the schema changed,** update the `IEntityTypeConfiguration` and run `/add-migration`; include the migration with the slice.
7. **Verify:** `dotnet build Bookify.sln`, then `dotnet test Bookify.sln` with Docker running. Architecture tests must pass.

## Non-negotiable conventions

- **Folder = use case.** `src/Bookify.Application/{Feature}/{UseCase}/` holds every Application file for that slice. Do not create a shared `Services/` layer.
- **Handlers are `internal sealed`** and end with `CommandHandler` / `QueryHandler`; architecture tests enforce both.
- **No manual handler/validator registration.** Scrutor scans handlers and decorators wrap validation/logging/caching; `AddValidatorsFromAssembly(..., includeInternalTypes: true)` picks up internal validators. Only a new repository needs Infrastructure DI registration (see `/add-entity`).
- **Commands:** repository for loading, Domain methods for rules, `IUnitOfWork.SaveChangesAsync` for persistence, `Result`/`Result<T>` for outcomes. Do not use `ApplicationDbContext` or Dapper for writes.
- **Queries:** Dapper via `ISqlConnectionFactory`, parameterized SQL, project directly into a per-slice response DTO, never return domain entities. Filter user-owned data with `IUserContext`.
- **Validators check shape, not business rules.** The validation decorator runs for command handlers and throws `ValidationException`; the API middleware returns 400 ProblemDetails. Commands carrying only an id (such as `ConfirmBookingCommand`) do not need a validator.
- **Domain events:** raise them inside Domain factories/methods (`RaiseDomainEvent`). The outbox job dispatches them later through `IDomainEventsDispatcher`. Do not publish from a command handler.
- **Caching:** implement `ICachedQuery<T>` for hot reads. Its `CacheKey` must be stable. Every command that mutates that data calls `ICacheService.RemoveAsync` with the same key — caching never invalidates automatically. `QueryCachingDecorator` is the only caching layer; do not add a pipeline behavior. `ConfirmBooking`/`CancelBooking` invalidate `bookings-{id}`; follow that pattern for new mutating commands.
- **Controllers** resolve the handler interface directly and translate the result. No business logic, no repository access.

## Naming reference

| Artifact | Pattern | Example |
|---|---|---|
| Command | `{Verb}{Entity}Command` | `CancelBookingCommand` |
| Query | `Get{X}Query` / `Search{X}Query` | `GetBookingQuery` |
| Handler | `{Command/Query}Handler` | `CancelBookingCommandHandler` |
| Validator | `{Command}Validator` | `ReserveBookingCommandValidator` |
| Response | `{X}Response` | `BookingResponse` |
| Domain event handler | `{Event}Handler` | `BookingReservedDomainEventHandler` |
| Controller | `{Feature}Controller` | `BookingsController` |
| Controller action | Verb + use case | `CancelBooking` |
| Unit test | `{UseCase}Tests` | `ReserveBookingTests` |
| Test method | `Handle_Should_{Outcome}_When{Condition}` | `Handle_Should_ReturnFailure_WhenUserIsNull` |
