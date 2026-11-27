# DDD & Clean Architecture — Study Guide

**Sources**

- **Bookify** — this repository. A rich-DDD booking application (.NET 8).
- **clean-architecture** — `C:\Users\mefar\Downloads\clean-architecture`. A pragmatic Clean Architecture template (.NET 10).
- **Article** — [Domain-Driven Design in .NET: Getting Started](https://milanjovanovic.tech/blog/domain-driven-design-dotnet-getting-started).

**Path convention:** paths without a prefix are relative to this repository (`Bookify/`). Paths prefixed `CleanArch/` are relative to the template repo.

> **Status note (2026-11-27):** Bookify has since run `/migrate-off-mediatr` and now targets `net11.0`. Statements below that describe Bookify as using `ISender`/`IPublisher`, pipeline behaviors, or `MediatR.Contracts` describe the pre-migration state and are kept for the comparison; Bookify's messaging now matches the CleanArch side of those comparisons.

---

## 1. Three ideas, disentangled

| Idea                           | Question it answers                                                | What it is not                                     |
| ------------------------------ | ------------------------------------------------------------------ | -------------------------------------------------- |
| **Clean Architecture**         | Where does code live, and which way do dependencies point?         | Not a folder convention. Not DDD.                  |
| **DDD (Domain-Driven Design)** | How do we model the business so code speaks the business language? | Not a project structure. Not a framework.          |
| **CQRS**                       | Should reads and writes use the same model/path?                   | Not automatically two databases or event sourcing. |

**Interview one-liner:** Clean Architecture manages dependencies. DDD manages complexity in the domain. CQRS manages the read/write split. They are orthogonal and can be combined in any subset.

- **Bookify** = Clean Architecture + rich DDD + CQRS-lite + transactional outbox.
- **clean-architecture** = Clean Architecture + light DDD + CQRS-lite, with an intentionally simple (anemic) domain.
- The blog article teaches **DDD modeling**; Bookify shows the full implementation; the template shows modern wiring.

---

## 2. The mental model

```
        ┌─────────────────────────────────────────┐
        │  Presentation / API                     │
        │  controllers or minimal-API endpoints   │
        └───────────────┬─────────────────────────┘
                        │ depends on
        ┌───────────────▼─────────────────────────┐
        │  Application                            │
        │  use cases: commands, queries, DTOs,    │
        │  validators, ports (interfaces)         │
        └───────────────┬─────────────────────────┘
                        │ depends on
        ┌───────────────▼─────────────────────────┐
        │  Domain                                 │
        │  entities, value objects, aggregates,   │
        │  domain events, repository *interfaces* │
        └───────────────▲─────────────────────────┘
                        │ implements
        ┌───────────────┴─────────────────────────┐
        │  Infrastructure                         │
        │  EF Core, Dapper, Redis, Keycloak,      │
        │  email, Quartz, outbox                  │
        └─────────────────────────────────────────┘
```

**The dependency rule:** source-code dependencies only point inward. The Domain knows nothing about EF Core, HTTP, or Redis. Infrastructure implements interfaces owned by the inner layers.

Canonical example:

- Interface in Domain: `src/Bookify.Domain/Bookings/IBookingRepository.cs:5`
- Implementation in Infrastructure: `src/Bookify.Infrastructure/Repositories/BookingRepository.cs:7`

Also called **ports and adapters** or **hexagonal architecture**; "onion architecture" is a close cousin. Same dependency rule, different vocabulary.

**Composition root:** `src/Bookify.Api/Program.cs:20` calls `AddApplication()` and `AddInfrastructure()`. CleanArch does the same at `CleanArch/src/Web.Api/Program.cs:16`.

---

## 3. The two projects at a glance

**Bookify** — vacation-rental booking (apartments, bookings, reviews, users). .NET 8. Four production projects (`Api`, `Application`, `Domain`, `Infrastructure`) plus five test projects. Demonstrates MediatR, FluentValidation, Dapper reads, EF Core writes, repositories, unit of work, domain events, transactional outbox, Quartz, Redis, Keycloak, API versioning, health checks.

**clean-architecture** — todo + user/auth API. .NET 10. Five production projects (`Web.Api`, `Application`, `Domain`, `Infrastructure`, `SharedKernel`) plus three test projects. Demonstrates minimal APIs (one class per endpoint), Scrutor handler registration and decorators, `DbContext` as unit of work, HybridCache, OpenTelemetry, idempotency filters, rate limiting, security headers, JWT + refresh tokens.

### Side-by-side

| Dimension           | Bookify                                                                                       | clean-architecture                                                         |
| ------------------- | --------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------- |
| Purpose             | Full course application                                                                       | Reusable reference template                                                |
| Domain complexity   | Rich: bookings, pricing, availability                                                         | Simple CRUD: todos, users                                                  |
| .NET                | 8                                                                                             | 10                                                                         |
| Domain model style  | **Rich** — private setters, factories, value objects                                          | **Anemic** — public setters, logic in handlers                             |
| Messaging           | **MediatR** + pipeline behaviors                                                              | Own marker interfaces + **Scrutor decorators**, handlers injected directly |
| API style           | MVC controllers, versioned                                                                    | **Minimal APIs**, one `IEndpoint` per feature                              |
| Read side           | **Dapper + raw SQL** (bypasses EF)                                                            | EF Core LINQ projections                                                   |
| Write side          | EF Core + **repositories + `IUnitOfWork`**                                                    | EF Core via **`IApplicationDbContext`**                                    |
| Domain events       | Entity → **outbox table** → Quartz job → MediatR                                              | Entity → after `SaveChanges` → **in-process dispatcher**                   |
| Validation          | FluentValidation **pipeline behavior** → exception → middleware                               | FluentValidation **decorator** → `Result` → ProblemDetails                 |
| Concurrency control | **`rowversion`** on `Apartment`                                                               | Not emphasized                                                             |
| Cache               | Redis via **pipeline behavior** (`ICachedQuery`)                                              | **HybridCache** directly in handlers                                       |
| Auth                | **Keycloak** (external IdP), permission claims                                                | Own JWT access + refresh tokens, permission policies                       |
| Extras              | Outbox, API versioning                                                                        | Idempotency filter, rate limiting, security headers, OpenTelemetry         |
| Tests               | Domain, application unit, integration (Postgres + Redis + Keycloak), functional, architecture | Application unit, integration (Postgres), architecture                     |

---

## 4. Concepts with code references

### 4.1 Entities — identity, not attributes

Both projects have an `Entity` base class that owns the domain-event list:

- Bookify: `src/Bookify.Domain/Abstractions/Entity.cs:3`
- CleanArch: `CleanArch/src/SharedKernel/Entity.cs:3`

**Bookify `Booking` — a proper entity:**

```csharp
private Booking(...) : base(id) { ... }          // private constructor
private Booking() { }                            // EF only
public Guid ApartmentId { get; private set; }    // no public setters
public static Booking Reserve(...)               // factory = the only legal creation path
```

`src/Bookify.Domain/Bookings/Booking.cs:8-90`

**CleanArch `TodoItem` — an anemic entity:**

```csharp
public sealed class TodoItem : Entity
{
    public Guid Id { get; set; }
    public string Description { get; set; }
    public bool IsCompleted { get; set; }
    // ... no behavior at all
}
```

`CleanArch/src/Domain/Todos/TodoItem.cs:5-16`

This is not a flaw. The article says DDD tactical patterns are overkill for simple CRUD — and a todo item is simple CRUD. The template is deliberately pragmatic; Bookify is deliberately rigorous.

**Rich vs anemic in two snippets:**

```csharp
// Bookify: the entity protects its own invariants
public Result Confirm(DateTime utcNow)
{
    if (Status != BookingStatus.Reserved)
        return Result.Failure(BookingErrors.NotReserved);

    Status = BookingStatus.Confirmed;
    ConfirmedOnUtc = utcNow;
    RaiseDomainEvent(new BookingConfirmedDomainEvent(Id));
    return Result.Success();
}
```

```csharp
// CleanArch: the handler mutates the entity from outside
todoItem.IsCompleted = true;
todoItem.CompletedAt = dateTimeProvider.UtcNow;
todoItem.Raise(new TodoItemCompletedDomainEvent(todoItem.Id));
```

`src/Bookify.Domain/Bookings/Booking.cs:92-105` vs `CleanArch/src/Application/Todos/Complete/CompleteTodoCommandHandler.cs:28-36`

**Interview phrasing:** Bookify keeps invariants inside the aggregate; the template uses a transaction-script style because the domain has no invariants worth protecting.

### 4.2 Value objects — no identity, validated on creation

Bookify has real value objects:

- `Money` with a currency-checking `+` operator — `src/Bookify.Domain/Shared/Money.cs:3-20`
- `DateRange.Create` rejects `start > end` — `src/Bookify.Domain/Bookings/DateRange.cs:15-27`
- `Rating.Create` returns `Result<Rating>` — `src/Bookify.Domain/Reviews/Rating.cs:13-21`
- `Name`, `Description`, `Email` as thin single-value records — `src/Bookify.Domain/Apartments/Name.cs:3`

CleanArch has essentially none — `string`, `Guid`, `enum Priority`.

**Persistence:** value objects are owned types/conversions, not separate tables. `src/Bookify.Infrastructure/Configurations/ApartmentConfiguration.cs:16-35` uses `OwnsOne` for `Address` and `Money`, and `HasConversion` for `Name`/`Description`.

**Nuance:** not every Bookify value object is fully "always-valid." `new Name(value)` and `new Email(value)` validate nothing; only `DateRange` and `Rating` enforce rules. The article's "always-valid model" guidance would push validation into the constructor.

### 4.3 Aggregates — the consistency boundary

An aggregate is a cluster of objects that must stay consistent in one transaction, with one root controlling all changes.

**Bookify `Booking`:**

- Owns `DateRange` and four `Money` values.
- Legal transitions only through methods: `Reserve → Confirm/Reject → Complete/Cancel`.
- Illegal transitions return a domain `Error`, not an exception.
- Raises a domain event on every transition.

`src/Bookify.Domain/Bookings/Booking.cs:64-157`

**Cross-aggregate rule — `Review`:**

```csharp
if (booking.Status != BookingStatus.Completed)
    return Result.Failure<Review>(ReviewErrors.NotEligible);
```

`src/Bookify.Domain/Reviews/Review.cs:43-52`

It reads another aggregate to decide, then stores only IDs (`BookingId`, `ApartmentId`, `UserId`). Aggregates reference each other by ID, not by object graph.

**A deliberate compromise worth discussing:**

```csharp
booking.RaiseDomainEvent(new BookingReservedDomainEvent(booking.Id));
apartment.LastBookedOnUtc = utcNow;   // mutating a different aggregate root
```

`src/Bookify.Domain/Bookings/Booking.cs:85-87`

Strict DDD says one transaction modifies one aggregate. Here `Apartment` is updated to support "recently booked" ordering and to piggyback on its `rowversion` for concurrency control. Pragmatic — and exactly the kind of trade-off a senior interviewer wants you to spot and defend.

### 4.4 Domain events — and the reliability problem

Both projects collect events inside the entity and clear them later. The difference is how they are published.

**Bookify — transactional outbox:**

1. `ApplicationDbContext.SaveChangesAsync` extracts events and writes them to `outbox_messages` in the same transaction as the business data. `src/Bookify.Infrastructure/ApplicationDbContext.cs:34-71`
2. A Quartz job polls unprocessed rows, deserializes them, and publishes via MediatR. `src/Bookify.Infrastructure/Outbox/ProcessOutboxMessagesJob.cs:42-79`
3. Each row records `processed_on_utc` or `error`, so failures are visible and retryable.

This solves the **dual-write problem**: you cannot atomically commit to Postgres and publish to a broker. Writing the event in the same transaction makes delivery reliable — at-least-once, eventually.

**CleanArch — in-process dispatch after commit:**

```csharp
List<IDomainEvent> domainEvents = ExtractDomainEvents();
int result = await base.SaveChangesAsync(cancellationToken);
await PublishDomainEventsAsync(domainEvents);
```

`CleanArch/src/Infrastructure/Database/ApplicationDbContext.cs:28-46`

The comment in that file explains the trade-off: before `SaveChanges` = same transaction; after = eventual consistency but handlers can fail. The custom dispatcher resolves `IDomainEventHandler<T>` and invokes them. `CleanArch/src/Infrastructure/DomainEvents/DomainEventsDispatcher.cs:7-39`

Consequence: if the process crashes between commit and dispatch, the event is lost. Fine for a welcome email; not fine for "payment captured → ship order."

**Dependency detail:**

- Bookify `IDomainEvent : INotification` pulls MediatR.Contracts into Domain — `src/Bookify.Domain/Abstractions/IDomainEvent.cs:5`.
- CleanArch `IDomainEvent` is a pure marker in `SharedKernel`; the adapter lives in Infrastructure — `CleanArch/src/SharedKernel/IDomainEvent.cs:3`.

CleanArch's is the cleaner dependency story; Bookify's is more convenient.

### 4.5 Repositories and Unit of Work

**Bookify — interfaces in Domain, implementations in Infrastructure:**

- `IBookingRepository` — `src/Bookify.Domain/Bookings/IBookingRepository.cs:5`
- `BookingRepository` — `src/Bookify.Infrastructure/Repositories/BookingRepository.cs:7`
- Generic base — `src/Bookify.Infrastructure/Repositories/Repository.cs:6`
- `IUnitOfWork` — `src/Bookify.Domain/Abstractions/IUnitOfWork.cs:3`
- Wired to `ApplicationDbContext` — `src/Bookify.Infrastructure/DependencyInjection.cs:78`

Handlers depend only on abstractions, which is why `ReserveBookingCommandHandler` is unit-testable with NSubstitute and no database. `src/Bookify.Application/Bookings/ReserveBooking/ReserveBookingCommandHandler.cs:11-34`

**CleanArch — no repositories; `IApplicationDbContext` exposes `DbSet`s:**

`CleanArch/src/Application/Abstractions/Data/IApplicationDbContext.cs:7-14`

Handlers use LINQ directly and call `SaveChangesAsync`. `DbContext` is already a unit of work and a repository-ish abstraction. Trade-off: less indirection and more query power, but Application couples to EF Core and handlers are harder to unit-test without a database (they use EF InMemory — `CleanArch/tests/Application.UnitTests/Abstractions/TestDbContext.cs:12`).

**Interview line:** Repositories are not mandatory in DDD. They buy testability and persistence ignorance; they cost query flexibility and an extra abstraction. Bookify chooses them; the template chooses DbContext.

### 4.6 CQRS — both do "CQRS-lite"

Neither project uses separate databases or event sourcing. Both separate command models from query models:

- Commands mutate and return `Result` / `Result<T>`.
- Queries return DTOs and never expose domain entities.

Bookify goes further: **writes through EF + aggregates, reads through Dapper + hand-written SQL.**

- `SearchApartmentsQueryHandler` — SQL with a `NOT EXISTS` availability check: `src/Bookify.Application/Apartments/SearchApartments/SearchApartmentsQueryHandler.cs:27-79`
- `GetBookingQueryHandler` — flat SQL projection: `src/Bookify.Application/Bookings/GetBooking/GetBookingQueryHandler.cs:22-60`

Reads don't need aggregates or change tracking, so bypassing the ORM is faster and simpler.

CleanArch queries use EF projections (`Select` into a DTO) and `PagedList`: `CleanArch/src/Application/Todos/Get/GetTodosQueryHandler.cs:16-55`.

### 4.7 Messaging — MediatR vs decorators

**Bookify — MediatR.** Controllers inject `ISender` and send commands/queries: `src/Bookify.Api/Controllers/Bookings/BookingsController.cs:17-52`.

Cross-cutting concerns are pipeline behaviors, registered in order:

```csharp
configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
configuration.AddOpenBehavior(typeof(QueryCachingBehavior<,>));
```

`src/Bookify.Application/DependencyInjection.cs:12-21`

Order matters: logging wraps everything, validation runs before the handler, caching short-circuits matching queries. Caching is opt-in via the `ICachedQuery` marker — `src/Bookify.Application/Abstractions/Caching/ICachedQuery.cs:7-12`.

**CleanArch — no MediatR.** `ICommand`/`IQuery` are empty marker interfaces; handlers are registered and decorated with Scrutor:

```csharp
services.Decorate(typeof(ICommandHandler<,>), typeof(ValidationDecorator.CommandHandler<,>));
services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingDecorator.CommandHandler<,>));
```

`CleanArch/src/Application/DependencyInjection.cs:13-29`

Endpoints inject the handler interface directly: `CleanArch/src/Web.Api/Endpoints/Todos/Create.cs:23-40`.

**Trade-off:** MediatR gives one pipeline and decoupled dispatch, at the cost of indirection. Direct injection is explicit and traceable, but every cross-cutting concern must be applied as a decorator or endpoint filter.

### 4.8 Results, errors, and HTTP

Both use the **Result pattern** so expected failures don't become exceptions.

- Bookify: `Result` / `Result<T>` with `Error(Code, Name)` — `src/Bookify.Domain/Abstractions/Result.cs:5`, `Error.cs:3`
- CleanArch: `Result` with `Error(Code, Description, ErrorType)` — `CleanArch/src/SharedKernel/Result.cs:5`, `Error.cs:3`

CleanArch's `ErrorType` maps directly to HTTP:

- `CustomResults.Problem` maps `Validation/Problem → 400`, `NotFound → 404`, `Conflict → 409`, else `500` — `CleanArch/src/Web.Api/Infrastructure/CustomResults.cs:21-58`
- Endpoints use `result.Match(Results.Ok, CustomResults.Problem)` — `CleanArch/src/Web.Api/Extensions/ResultExtensions.cs:5-21`

Bookify maps errors in controllers and handles validation exceptions in middleware — `src/Bookify.Api/Middleware/ExceptionHandlingMiddleware.cs:50-67`.

**Subtle but interview-relevant:** Bookify's validation behavior throws; CleanArch's decorator returns a failure `Result`. Exceptions for expected validation failures are debatable — they're control flow and they allocate. The Result approach is more consistent with "expected failure ≠ exceptional."

### 4.9 Validation at two levels

- **Input/shape validation** (required fields, max length, email format) → FluentValidation.
  - Bookify: `RegisterUserCommandValidator` — `src/Bookify.Application/Users/RegisterUser/RegisterUserCommandValidator.cs:5-17`
  - CleanArch: `CreateTodoCommandValidator` — `CleanArch/src/Application/Todos/Create/CreateTodoCommandValidator.cs:5-13`
- **Business invariants** (legal state transition, rating 1–5, date order) → domain.
  - `Booking.Confirm`, `Rating.Create`, `DateRange.Create`.

If an invariant is duplicated, the domain one is the source of truth; the validator is a fast, friendly rejection.

### 4.10 Persistence details worth noticing

- **EF configurations are separate classes**, not attributes on entities: `IEntityTypeConfiguration<T>` in Infrastructure. Domain stays persistence-ignorant.
- **`rowversion` concurrency token:** `src/Bookify.Infrastructure/Configurations/ApartmentConfiguration.cs:38`.
- **Double-booking prevention:** the pre-check is `IsOverlappingAsync` — `src/Bookify.Infrastructure/Repositories/BookingRepository.cs:21-35`; the real guard is optimistic concurrency. Two racing requests update the same apartment row; one `SaveChanges` throws `DbUpdateConcurrencyException`, converted to `ConcurrencyException` (`src/Bookify.Infrastructure/ApplicationDbContext.cs:44-47`), mapped to `BookingErrors.Overlap` (`ReserveBookingCommandHandler.cs:74-77`).

**Interview story:** a pre-check is advisory; the database constraint is the guarantee. Alternative: a Postgres exclusion constraint on a `tstzrange`.

### 4.11 Tests — what each layer buys you

- **Domain unit tests** — pure, no mocks: `Booking.Reserve` raises the right event — `test/Bookify.Domain.UnitTests/Bookings/BookingTests.cs:16-32`
- **Application unit tests** — handlers with substituted ports — `test/Bookify.Application.UnitTests/Bookings/ReserveBookingTests.cs:31-48` (NSubstitute)
- **Integration tests** — real HTTP + real infrastructure via Testcontainers. Bookify spins Postgres, Redis, **and Keycloak** — `test/Bookify.Application.IntegrationTests/Infrastructure/IntegrationTestWebAppFactory.cs:18-37`; CleanArch spins Postgres 17 — `CleanArch/tests/IntegrationTests/IntegrationTestWebAppFactory.cs:11-41`
- **Functional tests** — API-level behavior (Bookify).
- **Architecture tests** — the dependency rule enforced in CI: `test/Bookify.ArchitectureTests/Layers/LayerTests.cs:7-62`, `CleanArch/tests/ArchitectureTests/Layers/LayerTests.cs:6-72`.

Clean Architecture is a convention until a test fails the build when someone references Infrastructure from Domain.

---

## 5. The five differences that actually matter

1. **Rich vs anemic domain.** Bookify encodes rules in entities and value objects; CleanArch encodes them in handlers. Bookify's domain is testable in isolation and hard to invalidate; CleanArch is faster for CRUD and easier to read for simple flows.
2. **Reliable vs in-process domain events.** Bookify's outbox guarantees at-least-once delivery and survives crashes; CleanArch's post-commit dispatch is simpler but can lose events. This is the difference between "demo" and "production" thinking.
3. **Repository + UoW vs DbContext as UoW.** Bookify trades query power for persistence ignorance and testability; CleanArch trades purity for directness. Both are defensible; know why you'd pick each.
4. **MediatR pipeline vs Scrutor decorators + direct injection.** MediatR centralizes cross-cutting concerns at the cost of indirection. Direct injection is traceable but requires explicit decoration. MediatR is also moving to a commercial license model — a real-world consideration in 2025+.
5. **Depth of infrastructure.** Bookify integrates an external IdP (Keycloak), Redis, Quartz, API versioning — enterprise wiring. CleanArch demonstrates modern .NET platform features (HybridCache, OpenTelemetry, rate limiting, idempotency). Neither is better; they answer different questions.

**Meta-point:** Bookify is what a full DDD application looks like when the domain is complex. The CleanArch template is what a pragmatic Clean Architecture skeleton looks like when the domain is simple. The article sits between them and teaches the modeling ideal — its `Reservation` aggregate is essentially Bookify's `Booking` with persistence stripped away.

---

## 6. Reading order

**Bookify — follow a write and a read (≈60 min):**

1. `src/Bookify.Domain/Bookings/Booking.cs`
2. `src/Bookify.Domain/Bookings/DateRange.cs` + `src/Bookify.Domain/Shared/Money.cs`
3. `src/Bookify.Application/Bookings/ReserveBooking/ReserveBookingCommandHandler.cs`
4. `src/Bookify.Infrastructure/ApplicationDbContext.cs` — the outbox conversion
5. `src/Bookify.Infrastructure/Outbox/ProcessOutboxMessagesJob.cs`
6. `src/Bookify.Application/Apartments/SearchApartments/SearchApartmentsQueryHandler.cs` — the Dapper read side
7. `test/Bookify.ArchitectureTests/Layers/LayerTests.cs`

**CleanArch — follow the wiring (≈30 min):**

1. `CleanArch/src/SharedKernel/Entity.cs`, `Result.cs`, `Error.cs`
2. `CleanArch/src/Domain/Todos/TodoItem.cs` — notice what's missing
3. `CleanArch/src/Application/Todos/Create/CreateTodoCommandHandler.cs`
4. `CleanArch/src/Infrastructure/Database/ApplicationDbContext.cs` — the `SaveChanges` comment is the lesson
5. `CleanArch/src/Infrastructure/DomainEvents/DomainEventsDispatcher.cs`
6. `CleanArch/src/Web.Api/Endpoints/Todos/Create.cs` + `CustomResults.cs`
7. `CleanArch/tests/ArchitectureTests/Layers/LayerTests.cs`

---

## 7. Interview drill — answer kernels

| Question                                   | Answer kernel (with code to cite)                                                                                                                                  |
| ------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| What is Clean Architecture?                | Dependency rule + boundaries + ports/adapters; inner layers know nothing of outer; composition root wires. Cite `IBookingRepository` vs `BookingRepository`.       |
| Clean Architecture vs DDD?                 | Orthogonal. CA = dependency management; DDD = modeling. Bookify has both; the template has CA with a simple domain.                                                |
| Entity vs value object?                    | Identity/lifecycle vs attributes/immutability. `Booking` vs `Money`/`DateRange`; VOs persisted with `OwnsOne`/`HasConversion`.                                     |
| What is an aggregate, and how big?         | Consistency + transaction boundary; one root; invariants; reference others by ID; keep small. `Booking` transitions; `Review` reads `Booking` status.              |
| How do you publish domain events reliably? | Dual-write problem → outbox in the same transaction → background publisher → at-least-once → idempotent handlers. Bookify vs the template's in-process dispatcher. |
| Repository or DbContext?                   | Repository buys persistence ignorance/testability; DbContext is already a UoW; trade-off, not dogma.                                                               |
| Did you do CQRS?                           | CQRS-lite: separate command/query models, same DB; Dapper reads vs EF writes in Bookify; EF projections in the template. Not event sourcing.                       |
| Where does validation live?                | Shape at the edge (FluentValidation); invariants in the domain; authorization in application.                                                                      |
| How do you prevent double booking?         | Pre-check is advisory; optimistic concurrency (`rowversion`) or a DB exclusion constraint is the guarantee; map conflict to a domain error.                        |
| How do you test each layer?                | Domain unit; handler unit with substituted ports; integration with Testcontainers; architecture tests enforce the dependency rule.                                 |
| When would you _not_ use DDD/CA?           | Simple CRUD, no invariants, small team — the template's todo domain is the example; the article says skip tactical DDD there.                                      |

### Five traps to avoid

1. "Clean Architecture = DDD." — One is dependencies, the other modeling.
2. "Domain events are reliable messages." — In-process notifications are not; outbox/integration events are.
3. "Every project needs repositories." — `DbContext` is a valid UoW.
4. "CQRS means two databases." — It means separate models; physical separation is optional.
5. "Aggregates should contain everything related." — Big aggregates kill concurrency and performance.

---

## 8. Next lessons

1. **Domain modeling deep dive** — entities, VOs, aggregates, invariants; refactor `TodoItem` into a rich model and feel the trade-off.
2. **Domain events, outbox, consistency** — trace a booking end-to-end; add an idempotent handler.
3. **CQRS & messaging** — MediatR pipeline vs decorators; add a cached query in each style.
4. **Persistence & concurrency** — EF mappings, owned types, `rowversion`; reproduce a double-booking race.
5. **Testing & architecture enforcement** — write one test of each kind; add an architecture rule.
6. **Mock interview** — whiteboard "cancel a booking" end-to-end, then 20 rapid-fire questions with feedback.
