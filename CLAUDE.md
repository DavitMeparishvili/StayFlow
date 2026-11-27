# Bookify — notes for Claude Code

Bookify is a DDD + Clean Architecture reference application for apartment bookings. Match the existing slices so generated code looks hand-written.

## Target framework and language

- Read the declared `TargetFramework` / `LangVersion` from `src/*/*.csproj` and `Directory.Build.props` before choosing syntax. All projects target `net11.0` (C# 15), pinned to SDK `11.0.100` by `global.json`; do not add `net8.0`-specific assumptions to new work.
- Use only features the declared target supports. Never set `LangVersion=preview` or use preview features. Never lower the language version.
- The build is analyzer-strict: `TreatWarningsAsErrors` and SonarAnalyzer are on. Keep it warning-free.

## Architecture (dependencies point inward)

- **Bookify.Domain** — entities (private parameterless ctor for EF, private setters, static factories), value objects, `Result`/`Error`, domain events (`IDomainEvent` marker + `IDomainEventHandler<T>`), repository interfaces. `Result` is a class today; `/migrate-to-union-results` replaces it with a C# 15 union now that the TFM is `net11.0`. No EF Core, Application, Infrastructure, or Api types, and no messaging-library types.
- **Bookify.Application** — one folder per use case under `{Feature}/{UseCase}/`: command/query, handler, validator (when input needs shape checks), response DTO, domain-event handler. Project-owned `ICommand`/`IQuery` + `ICommandHandler`/`IQueryHandler`; no MediatR. Writes use repositories + `IUnitOfWork`; reads use Dapper via `ISqlConnectionFactory`. References Domain only.
- **Bookify.Infrastructure** — EF Core + PostgreSQL (snake_case), `IEntityTypeConfiguration` classes, repositories, Dapper connection factory, Redis cache, Keycloak auth, Quartz outbox, `DomainEvents` dispatcher, migrations. References Application.
- **Bookify.Api** — thin MVC controllers (handler interfaces directly), request records, API versioning, permission attributes, exception middleware, Swagger, health checks. References Application + Infrastructure.

`test/Bookify.ArchitectureTests` enforces layer dependencies, handler/validator naming and non-public visibility (decorators under `Abstractions/Behaviors` are excluded from the naming rules), domain-event sealing/suffix, and private parameterless entity constructors.

## Conventions

- **CQRS via project-owned handlers.** Handlers are `internal sealed`, named `{UseCase}CommandHandler` / `{UseCase}QueryHandler`, discovered by Scrutor scanning in `Application/DependencyInjection`, and wrapped by validation/logging/caching decorators registered with `services.Decorate(...)` (last `Decorate` is outermost: commands log → validate → handle, queries log → cache → handle). Never add MediatR types or packages.
- **Commands** change state: load through a repository, put business rules in the Domain, call `IUnitOfWork.SaveChangesAsync`, and return `Result`/`Result<T>`. Expected failures use a `{Feature}Errors` value; never throw for them.
- **Queries** are reads: Dapper + `ISqlConnectionFactory`, parameterized SQL, snake_case columns aliased to PascalCase DTO properties. Filter user-owned data by `IUserContext.UserId` (or `IdentityId` when the query is identity-based).
- **Validation.** Commands with user-supplied shape get an internal `{Command}Validator : AbstractValidator<T>`; the validation decorator throws `ValidationException`, which the API middleware maps to 400 ProblemDetails. Do not re-check input shape in handlers; domain invariants still belong in the Domain.
- **Domain events are asynchronous.** `ApplicationDbContext.SaveChangesAsync` writes them to `outbox_messages`; the Quartz `ProcessOutboxMessagesJob` dispatches them through the project-owned `IDomainEventsDispatcher`. Raise events in the Domain; do not publish directly from a handler.
- **Time.** Inject `IDateTimeProvider` in Application/Infrastructure; Domain methods accept `DateTime utcNow`. No `DateTime.UtcNow`/`DateTime.Now` in Domain or Application.
- **Caching.** Cached reads implement `ICachedQuery<T>` (`CacheKey`, `Expiration`); `QueryCachingDecorator` handles the read. Any command that mutates cached data must call `ICacheService.RemoveAsync` for the same key(s). Known gap: `ConfirmBooking`/`CancelBooking` do not invalidate `GetBooking`; fix it when touching those slices.
- **Controllers.** `[ApiController]`, `[ApiVersion(ApiVersions.V1)]`, route `api/v{version:apiVersion}/{feature}`, class-level `[Authorize]` or `[AllowAnonymous]` (Users uses per-action attributes); translate results explicitly (`Ok(result.Value)`, `NotFound()`, `BadRequest(result.Error)`, `CreatedAtAction`, `Unauthorized`). No business logic.
- **Request mapping.** Request records map to commands with an explicit `internal static class {Request}Extensions` in the same folder/namespace: `{Command} command = request.ToCommand();`. Pure field copy with named constructor arguments; the request is the receiver, never the command. Declare the command type explicitly (`var` fails `IDE0008`). No AutoMapper/Mapster. See `/migrate-to-request-mapping`.
- **Authorization.** `[HasPermission(Permissions.X)]` with a constant in `Controllers/Permissions.cs`; roles live in `Roles.cs`.
- **Persistence.** Configurations auto-apply from `Infrastructure/Configurations`; `UseSnakeCaseNamingConvention()`; entities hold FK ids and owned value objects, not navigation collections. Migrations live in `Infrastructure/Migrations`.

## Build, run, test

```bash
dotnet build Bookify.sln
dotnet test Bookify.sln          # needs Docker: Testcontainers starts PostgreSQL, Redis, and Keycloak
dotnet run --project src/Bookify.Api
docker compose up -d             # PostgreSQL, Keycloak, Redis, Seq
```

- Development applies migrations on startup. New migration:
  `dotnet ef migrations add {Name} --project src/Bookify.Infrastructure --startup-project src/Bookify.Api`
- Keycloak: http://localhost:18080 · Seq: http://localhost:8081 · health: `/health`
- The solution includes `docker-compose.dcproj`; if a solution-level restore/list command reports `NU1105`, run the same command against the individual csproj files instead.
- The repo may not be a git repository. Do not assume `git diff`; if git is unavailable, review named files or directories instead.
- If the solution is migrated to `.slnx` (or the TFM changes), use the file the repo actually has; do not create a parallel solution.

## Non-negotiables

- Never violate the dependency direction; `LayerTests` and `ArchitectureTests` enforce it.
- Never return domain entities from queries or leak `IQueryable` across layers.
- Never edit an applied migration; add a new one.
- Never suppress analyzer warnings; fix the code or update `.editorconfig` with a documented reason.
- Never use `DateTime.UtcNow` outside `Infrastructure/Clock`.
- Never add `LangVersion=preview` or preview features.
- **MediatR is not free.** Do not add MediatR packages or types; migrate existing usage with `/migrate-off-mediatr`.
- **Union results are C# 15.** The solution targets `net11.0`, so `union` is available; migrate `Result` through `/migrate-to-union-results` rather than ad-hoc. After that migration, do not reintroduce the class-era `Result.Success`/`Result.Failure`/`IsFailure`/`Error` APIs.
- New repositories are the only DI change a feature normally needs: register them in `Infrastructure/DependencyInjection.AddPersistence`.

## Skills

| Skill | Use |
|---|---|
| `/add-feature` | Scaffold a command or query end to end (Application + controller + tests) |
| `/add-entity` | Add an entity/value objects, errors, events, repository, EF configuration, migration |
| `/add-tests` | Backfill unit, integration, functional, domain, and validator tests |
| `/add-migration` | Create and apply an EF Core migration |
| `/add-background-job` | Add a Quartz job and schedule |
| `/ca-review` | Review changes against Bookify conventions |
| `/csharp-standards` | C# 12–15 catalog and Bookify idioms (load before writing C#) |
| `/migrate-off-mediatr` | Replace MediatR with project-owned handlers, Scrutor decorators, and a domain-event dispatcher |
| `/migrate-to-request-mapping` | Replace inline request→command construction in controllers with explicit `{Request}Extensions.ToCommand()` mappings |
| `/upgrade-dotnet` | Upgrade the SDK, target frameworks, packages, and Docker images |
| `/migrate-to-union-results` | Replace `Result`/`Result<T>` with C# 15 union types after the .NET 11 upgrade |

Agents: `dotnet-reviewer` (read-only review), `dotnet-check-runner` (build/test output isolation), `legacy-csharp-scanner` (modernization scan).

## Where a new rule goes

1. Compiler/analyzer can enforce it → `.editorconfig` or `Directory.Build.props`.
2. Short always/never for C# → `.claude/rules/csharp.md`.
3. Procedure or reference material → `.claude/skills/`.
4. Rationale for humans → `docs/`.
