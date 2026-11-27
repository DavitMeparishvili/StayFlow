---
name: ca-review
description: Use when reviewing pending Bookify changes, auditing a feature against Clean Architecture conventions, or checking work before commit.
argument-hint: [optional: files, folder, or feature; defaults to the current diff or the named area]
---

# Bookify Convention Review

Review the given scope against Bookify's conventions. Report findings with `file:line`, ordered by severity. Do not change files unless explicitly asked.

## Scope

- If git is available, use `git status --short`, `git diff`, and untracked files.
- The repo may not be a git repository. If git is unavailable, do not fail: review the files, folder, or feature the user named. If nothing was named, ask for a target — do not invent a diff.
- Never run write commands, migrations, or tests that mutate state.

## Checklist

### Layer boundaries (blockers)

- Domain has no EF Core, Application, Infrastructure, or Api dependencies. `IDomainEvent` is a plain marker; no messaging library is referenced.
- Application references Domain only; data access is through repository interfaces or `ISqlConnectionFactory`; no `using Bookify.Infrastructure.*`.
- Persistence (keys, conversions, relationships, row versions) lives in `Infrastructure/Configurations`, not on entities.
- Api controllers contain no business logic — only binding, handler dispatch (`ICommandHandler`/`IQueryHandler` directly), and result translation.
- `test/Bookify.ArchitectureTests` still passes; no test was weakened to hide a violation.

### Slice structure

- One folder per use case under `src/Bookify.Application/{Feature}/{UseCase}/`; all slice files live there.
- Naming: `{Verb}{Entity}Command` / `Get{X}Query` / `Search{X}Query` / `...Handler` / `...Validator` / `{X}Response`.
- Handlers are `internal sealed` and end with `CommandHandler` / `QueryHandler`; validators are internal and end with `Validator`.
- **MediatR is not free.** Flag any new `MediatR`, `IRequest`, `IRequestHandler`, `INotification`, `INotificationHandler`, `ISender`, `IPublisher`, `IPipelineBehavior`, or `AddMediatR` usage as a blocker. Target: project-owned messaging interfaces, Scrutor scanning, validation/logging/caching decorators, direct handler resolution.
- In the target state there is no manual handler/validator registration; only new repositories are added to `Infrastructure/DependencyInjection.AddPersistence`. In the transitional state, registration stays in `Application/DependencyInjection`.
- Queries project directly into a per-slice DTO; no domain entities cross the Application boundary.
- Request DTOs map to commands with an `internal static class {Request}Extensions` beside the record in `Bookify.Api` (`request.ToCommand()`); flag inline `new {Command}(request...)` and any mapping library.

### Error handling

- Expected failures return `Result` / `Result<T>` (C# 15 unions); return the `Errors` value directly — no exceptions for control flow and no try/catch around business rules.
- Errors come from `{Entity}Errors` with `"{FeatureSingular}.{Reason}"` codes. Existing `Booking.Found`, `User.Found`, and the duplicate `Booking.NotReserved` are known defects — flag new code that copies them.
- Controllers translate explicitly; no hand-rolled ProblemDetails.

### Validation and security

- Commands with user-supplied shape have a FluentValidation validator; handlers do not re-check shape.
- Commands acting on user-owned data enforce ownership through `IUserContext` (filter or compare) and return `NotFound`/`Unauthorized` rather than leaking existence.
- New endpoints carry `[Authorize]`, `[AllowAnonymous]`, or `[HasPermission(...)]`. Feature controllers use class-level `[Authorize]`; `UsersController` uses per-action attributes for register/login/me — follow the nearest pattern.
- SQL is parameterized; no interpolation of user input.
- No `DateTime.UtcNow`/`DateTime.Now` in Domain or Application; `IDateTimeProvider` or a `utcNow` parameter is used.

### State changes, events, and caching

- Aggregates raise domain events via `RaiseDomainEvent`; handlers do not publish directly.
- The outbox dispatches through `IDomainEventsDispatcher`.
- Cached queries implement `ICachedQuery<T>` with a stable key; every mutating command must invalidate the affected key(s) through `ICacheService.RemoveAsync` (`ConfirmBooking`/`CancelBooking` invalidate `bookings-{id}`).
- `IUnitOfWork.SaveChangesAsync` is called for writes; Dapper is not used for writes.

### Persistence and migrations

- `IEntityTypeConfiguration` uses `ToTable` with snake_case, proper keys/conversions, FK-only relationships.
- Entities have a private parameterless constructor and private setters.
- A model change has a matching migration; applied migrations were not edited.
- Concurrency-sensitive aggregates use `IsRowVersion()` where appropriate.

### Background jobs (when touched)

- Quartz 4 `IJob` with `[DisallowConcurrentExecution]`, options-driven interval, and the `cancellationToken` from `ValueTask Execute(...)` honored.
- No `BackgroundService`/`PeriodicTimer` scheduling.
- Operation is idempotent and batched.

### Tests

- Changed handlers have unit tests for every failure branch and the happy path (persisted state/interactions).
- Changed validators have a failing case per rule plus a valid command.
- New endpoints have integration and/or functional coverage, including 401 and error translation.
- Domain rules/events have domain tests.
- Test naming and Arrange/Act/Assert match the existing suites.

### Union results

- `Result`/`Result<T>` are C# 15 unions; flag class-era `Result.Success`, `Result.Failure`, `Result.Create`, `.IsFailure`, or `.Error`.
- Handlers/domain methods return the value or `Error` directly; void success is `Success.Value`.
- Every boundary `switch` has success, `Error`, and `null` arms; `default` unions hold null.
- Controllers/tests pattern-match; no typed `.Value` access (the union's `Value` is `object?`).
- Caching uses `CachedSuccess<T>`; the union itself is never serialized to Redis.
- `Result<Error>` and success types that are a base of `Error` are rejected (CS0457/overlap).

### C# and analyzers

- Build is warning-free; no ad-hoc suppression. A `.editorconfig` analyzer exception is acceptable only with a documented reason (for example `CA1508`, which misreads union case patterns as dead code).
- Nullable annotations are honest; async is all the way; `CancellationToken` flows.
- Language features stay within the declared `TargetFramework`; no preview features.

## Output

Group findings:

1. **Blockers** — layer violations, missing auth/ownership, SQL injection, exceptions for expected failures, edited applied migrations.
2. **Convention violations** — naming, slice structure, error codes, missing events/invalidation, unregistered repository.
3. **Test gaps** — missing branches, suites, or assertions.
4. **Verification** — commands run and results, if any.
5. **Verdict** — ready to commit, or what must change first.

For each finding: `file:line`, what is wrong, why it matters, and the one-line fix. Do not invent findings; "no blockers" is a valid result. Run `dotnet build Bookify.sln` (and `dotnet test Bookify.sln` when asked and Docker is available) to confirm.
