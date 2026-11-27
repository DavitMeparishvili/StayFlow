---
name: add-tests
description: Use when adding, backfilling, or improving tests for a Bookify use case, handler, validator, endpoint, or domain entity.
argument-hint: <use case, entity, or feature to cover, e.g. "ConfirmBooking" or "the Reviews feature">
---

# Add Tests for an Existing Slice

Bookify expects layered coverage. Read the target code first, then mirror the closest existing test class.

## Workflow

1. **Locate the slice.** Find the command/query, handler, validator, aggregate, and controller. List every outcome: each guard clause (`Result.Failure(...)`), each domain failure, and the happy path.
2. **Check what exists** in the five test projects (see below). Extend an existing class instead of duplicating it.
3. **Handler unit tests** — one test per failure branch plus a happy path. Mock repositories and `IUnitOfWork` with NSubstitute; use the `ApartmentData` / `UserData` factories.
4. **Validator tests** — one failing case per rule plus a fully valid command. Use `FluentValidation.TestHelper`.
5. **Domain tests** — invariants and raised events. Inherit `BaseTest` for `AssertDomainEventWasPublished<T>`.
6. **Integration tests** — resolve the handler interface (`GetHandler<T>()`) against Testcontainers PostgreSQL/Redis/Keycloak; in the transitional MediatR state use `Sender.Send`; assert persisted state by re-reading it.
7. **Functional tests** — exercise the HTTP surface (401 without a token, happy path, error translation) with `BaseFunctionalTest`.
8. **Run** `dotnet test Bookify.sln` with Docker running; fix failures before finishing.

## Test projects and bases

| Project | Base / helpers | Use for |
|---|---|---|
| `Bookify.Domain.UnitTests` | `BaseTest`, `AssertDomainEventWasPublished<T>` | Aggregate rules, value objects, events |
| `Bookify.Application.UnitTests` | NSubstitute mocks; `InternalsVisibleTo` exposes `internal` handlers/validators | Handler branches, validators |
| `Bookify.Application.IntegrationTests` | `BaseIntegrationTest` (`GetHandler<T>()`, `DbContext`; `Sender` while the MediatR migration is pending) | Real persistence + handler decorators |
| `Bookify.Api.FunctionalTests` | `BaseFunctionalTest` (`HttpClient`, `GetAccessToken`) | HTTP status codes, auth, serialization |
| `Bookify.ArchitectureTests` | `BaseTest` (assemblies) | Layer/naming/visibility guarantees |

## Union results

If `/migrate-to-union-results` has landed, assert through pattern matching (`AssertSuccess` / `AssertFailure` helpers in that skill), not `.Error`/`.IsSuccess`. The union's `Value` is `object?`; never use it for typed assertions.

## Naming and structure

- Handler test class: `{UseCase}Tests` (Bookify style, not `...HandlerTests`).
- Validator test class: `{Command}ValidatorTests`.
- Domain test class: `{Entity}Tests`.
- Functional/integration class: `{Feature}Tests` or `{UseCase}Tests`.
- Method names: `Handle_Should_{Outcome}_When{Condition}` for handlers; `{Action}_Should_{Outcome}_When{Condition}` elsewhere.
- Every test uses `// Arrange` / `// Act` / `// Assert`.
- Assert exact domain errors (`result.Error.Should().Be(BookingErrors.NotFound)`), not just `IsFailure`.
- Verify side effects (`Received(1).Add(...)`, `Received(1).SaveChangesAsync(...)`) where the handler's job is persistence.
- Do not mock the DbContext or the messaging infrastructure; mock only interfaces (`I*Repository`, `IUnitOfWork`, `IDateTimeProvider`, `IUserContext`, external services).
- Do not add MediatR types to tests. The target style resolves project-owned handlers directly; `/migrate-off-mediatr` covers the base-class change.

## Templates

Full annotated templates for all five layers: [../add-feature/references/tests.md](../add-feature/references/tests.md).

## Commands

```bash
dotnet build Bookify.sln
dotnet test Bookify.sln
```

Docker must be running for integration and functional tests. If Docker is unavailable, run the unit and architecture test projects explicitly and say which suites were skipped.

## Rules

- Do not weaken an architecture test to make a change pass; fix the code.
- Do not assert on implementation details that the public behavior doesn't promise.
- Keep integration tests independent: each test seeds the state it needs and asserts observable state.
