# StayFlow

An apartment-booking API built as a reference implementation of **Domain-Driven Design**, **Clean Architecture**, and **CQRS** on **.NET 11 / C# 15**.

It covers the full slice — authentication through Keycloak, apartment search, booking reservations with overlap detection, and reviews for completed stays — while keeping the dependency direction strictly inward and the HTTP layer thin.

> **Naming:** the repository is StayFlow. The solution, projects, and namespaces keep the original `Bookify.*` naming from the reference application this project started from.

## Stack

| Area | Choice |
|---|---|
| Runtime | .NET 11 (SDK `11.0.100`, pinned by `global.json`), C# 15 |
| Web | ASP.NET Core MVC controllers, API versioning, Swagger |
| Domain modelling | DDD aggregates, value objects, domain events, C# 15 union results |
| Writes | EF Core, PostgreSQL, `IUnitOfWork`, optimistic concurrency |
| Reads | Dapper + parameterized SQL into per-slice DTOs |
| Messaging | Project-owned `ICommand`/`IQuery` handlers, Scrutor decorators (no MediatR) |
| Domain events | Transactional outbox (`outbox_messages`) dispatched by Quartz |
| Caching | Redis, query caching decorator with key invalidation |
| Auth | Keycloak (OIDC), permission-based authorization |
| Validation | FluentValidation + ProblemDetails middleware |
| Observability | Serilog + Seq |
| Tests | xUnit, FluentAssertions, NSubstitute, Testcontainers |

## Architecture

```mermaid
flowchart TB
    Api["Bookify.Api"] --> Application["Bookify.Application"]
    Api --> Infrastructure["Bookify.Infrastructure"]
    Infrastructure --> Application
    Application --> Domain["Bookify.Domain"]
```

| Project | Responsibility |
|---|---|
| `Bookify.Domain` | Entities, value objects, error catalogs, domain events, `Result`/`Result<T>` unions, repository interfaces. No framework dependencies. |
| `Bookify.Application` | One folder per use case (`{Feature}/{UseCase}`): command/query, handler, validator, response DTO, domain-event handler. Reads use Dapper; writes go through repositories and `IUnitOfWork`. |
| `Bookify.Infrastructure` | EF Core configurations and migrations, repository implementations, Dapper connection factory, Redis cache, Keycloak integration, Quartz outbox processor. |
| `Bookify.Api` | Thin controllers, request records with `ToCommand()` mapping, API versioning, permission attributes, exception middleware, Swagger, health checks. |

## What it demonstrates

- **CQRS without MediatR** — project-owned `ICommand`/`IQuery` markers and handlers, discovered by Scrutor and wrapped by validation, logging, and caching decorators registered with `services.Decorate(...)`.
- **Results as C# 15 unions** — `Result(Success, Error)` and `Result<T>(T, Error)`. Handlers return the value or an `Error` directly; controllers pattern-match with an explicit `null` arm. The cache stores a `CachedSuccess<T>` envelope because System.Text.Json cannot round-trip a multi-case union.
- **Transactional outbox** — domain events are written in the same transaction and dispatched asynchronously by a Quartz job, so side effects never break the request.
- **Read/write separation** — EF Core and repositories for writes, Dapper and hand-tuned SQL for reads.
- **Cache invalidation** — `GetBooking` is cached; `ConfirmBooking` and `CancelBooking` remove `bookings-{id}` after saving.
- **Ownership enforcement** — user-owned reads filter on `IUserContext.UserId`.

## API

All routes are versioned under `/api/v1`.

| Method | Route | Auth | Description |
|---|---|---|---|
| `POST` | `/api/v1/users/register` | anonymous | Create a user in Keycloak and locally |
| `POST` | `/api/v1/users/login` | anonymous | Exchange credentials for an access token |
| `GET` | `/api/v1/users/me` | `users:read` | Current user |
| `GET` | `/api/v1/apartments?startDate=&endDate=` | bearer | Available apartments for a date range |
| `GET` | `/api/v1/bookings/{id}` | bearer | The current user's booking |
| `POST` | `/api/v1/bookings` | bearer | Reserve an apartment |
| `POST` | `/api/v1/reviews` | bearer | Review a completed booking |

The `confirm`, `cancel`, `complete`, and `reject` booking use cases exist in `Bookify.Application` with tests, but are not exposed as HTTP endpoints in this snapshot.

Interactive documentation is available at `/swagger` in Development.

## Getting started

### Prerequisites

- .NET SDK **11.0.100** (or a compatible `11.0.x` with `rollForward: latestFeature`)
- Docker Desktop 25+ (Engine API 1.44+), required for Compose and Testcontainers

### Run the full stack

```bash
docker compose up -d --build
```

| Service | Address |
|---|---|
| API | http://localhost:5000 (HTTPS: https://localhost:5001) |
| Swagger | http://localhost:5000/swagger |
| Health | http://localhost:5000/health |
| Keycloak | http://localhost:18080 (`admin` / `admin`) |
| Seq | http://localhost:8081 |
| PostgreSQL | localhost:5432 (`postgres` / `postgres`, database `bookify`) |
| Redis | localhost:6379 |

In Development the API applies EF Core migrations on startup and seeds 100 demo apartments.

### Run the API from the host

Compose publishes all infrastructure ports, so start the dependencies and point the API at `localhost` instead of the compose service names:

```bash
docker compose up -d bookify-db bookify-redis bookify-idp bookify-seq
```

```bash
ConnectionStrings__Database="Host=localhost;Port=5432;Database=bookify;Username=postgres;Password=postgres;" \
ConnectionStrings__Cache="localhost:6379" \
Authentication__Issuer="http://localhost:18080/realms/bookify" \
Authentication__MetadataUrl="http://localhost:18080/realms/bookify/.well-known/openid-configuration" \
Keycloak__AdminUrl="http://localhost:18080/admin/realms/bookify/" \
Keycloak__TokenUrl="http://localhost:18080/realms/bookify/protocol/openid-connect/token" \
dotnet run --project src/Bookify.Api
```

In PowerShell, set each variable with `$env:Name = "value"` before `dotnet run`.

### Smoke test

```bash
curl -X POST http://localhost:5000/api/v1/users/register \
  -H "Content-Type: application/json" \
  -d '{"email":"demo@test.com","firstName":"Demo","lastName":"User","password":"12345"}'

curl -X POST http://localhost:5000/api/v1/users/login \
  -H "Content-Type: application/json" \
  -d '{"email":"demo@test.com","password":"12345"}'
```

Use the returned `accessToken` as `Authorization: Bearer <token>` for the authenticated endpoints.

## Build and test

```bash
dotnet build Bookify.sln
dotnet test Bookify.sln
```

| Test project | Scope |
|---|---|
| `Bookify.Domain.UnitTests` | Aggregate rules, value objects, domain events |
| `Bookify.Application.UnitTests` | Handler branches with NSubstitute, validators |
| `Bookify.Application.IntegrationTests` | Handlers through real decorators against PostgreSQL, Redis, and Keycloak |
| `Bookify.Api.FunctionalTests` | HTTP surface, authentication, status-code translation |
| `Bookify.ArchitectureTests` | Layer dependencies, naming, visibility, entity shape |

Integration and functional tests use Testcontainers and therefore need Docker. If a solution-level restore reports `NU1105` because of `docker-compose.dcproj`, build the projects directly:

```bash
dotnet build src/Bookify.Api/Bookify.Api.csproj
```

The authenticated functional tests depend on Keycloak issuing tokens; with `quay.io/keycloak/keycloak:latest` they can fail if the imported realm changes. The unit, domain, architecture, and integration suites pass independently.

## Repository layout

```
src/
  Bookify.Domain/           # entities, value objects, events, Result unions, repository interfaces
  Bookify.Application/      # use-case slices, handlers, validators, DTOs, decorators
  Bookify.Infrastructure/   # EF Core, Dapper, Redis, Keycloak, Quartz outbox, migrations
  Bookify.Api/              # controllers, request mapping, middleware, Swagger, health checks
test/
  Bookify.Domain.UnitTests/
  Bookify.Application.UnitTests/
  Bookify.Application.IntegrationTests/
  Bookify.Api.FunctionalTests/
  Bookify.ArchitectureTests/
docs/
  ddd-and-clean-architecture-study-guide.md
```

## Configuration note

`src/Bookify.Api/appsettings.Development.json` contains the local-only demo credentials used by the Compose stack (PostgreSQL and Keycloak clients). They are not production secrets — supply real values through user-secrets or environment variables in any other environment.

## Attribution

This project started from the **Bookify** reference application in Milan Jovanović's *Pragmatic Clean Architecture* course, and has since been upgraded to .NET 11 / C# 15, had MediatR removed in favour of project-owned handlers, and migrated to union results. See [milanjovanovic.tech](https://www.milanjovanovic.tech/) for the original material.
