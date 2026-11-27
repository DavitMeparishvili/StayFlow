# Bookify agentic workflow

Adapted from two reference setups:

- `clean-architecture` — workflow skills for a Clean Architecture .NET solution.
- `MyApp` — path-scoped C# rules, a language-standards skill, and example subagents.

Everything here is rewritten for Bookify's actual stack: CQRS, repositories + `IUnitOfWork` for writes, Dapper for reads, MVC controllers with API versioning, FluentValidation, an outbox processed by Quartz, Redis caching, Keycloak auth, and xUnit + FluentAssertions + NSubstitute + Testcontainers.

MediatR is no longer free and has been removed from Bookify (`/migrate-off-mediatr`). The messaging style is the `clean-architecture` reference's: project-owned `ICommand`/`IQuery` + handlers, Scrutor scanning, validation/logging/caching decorators, and a project-owned `IDomainEventsDispatcher`. Do not add MediatR types or packages.

## Skills

| Skill | Invoke with | What it does |
|---|---|---|
| **add-feature** | `/add-feature cancel a booking` | Scaffolds a command or query, handler, validator when needed, controller action, and tests. |
| **add-entity** | `/add-entity review with rating and comment` | Adds value objects/entity, errors, events, repository, EF configuration, DI registration, and migration. |
| **add-tests** | `/add-tests ConfirmBooking` | Backfills unit, validator, integration, functional, and domain tests. |
| **add-migration** | `/add-migration Add_Reviews` | Creates and applies an EF Core migration (Infrastructure, Api startup). |
| **add-background-job** | `/add-background-job delete expired bookings hourly` | Adds a Quartz job with DI registration and a schedule. |
| **ca-review** | `/ca-review` | Reviews a diff, named files, or a feature against Bookify conventions. |
| **csharp-standards** | `/csharp-standards` | C# 12–15 catalog and Bookify idioms; load it when writing C#. |
| **migrate-to-request-mapping** | `/migrate-to-request-mapping` | Replaces inline request→command construction in controllers with explicit `{Request}Extensions.ToCommand()` mappings. |
| **migrate-off-mediatr** | `/migrate-off-mediatr` | Replaces MediatR with project-owned handlers, Scrutor decorators, and a domain-event dispatcher. |
| **upgrade-dotnet** | `/upgrade-dotnet` | Upgrades the SDK, target frameworks, package families, Docker images, and workflow assumptions. |
| **migrate-to-union-results** | `/migrate-to-union-results` | Replaces `Result`/`Result<T>` with C# 15 union types after the .NET 11 upgrade. |

`bootstrap` from the reference pack is intentionally omitted: Bookify is an application, not a template to rename and strip.

## How the pieces fit

| Layer | Holds | Loads |
|---|---|---|
| `CLAUDE.md` | project facts, commands, non-negotiables, pointers | every session |
| `.claude/rules/csharp.md` | short musts for C# work | when a `*.cs` / `*.csproj` file is touched |
| `.claude/rules/messaging.md` | no MediatR; current CQRS style | when Application/Domain/controllers/outbox files are touched |
| `.claude/skills/` | procedures and reference material | on demand (description match or `/name`) |
| `.claude/agents/` | isolated review, build/test, and scanning workers | description always; runs on delegation |
| `Directory.Build.props`, `.editorconfig` | analyzer/style enforcement | compiler |
| `test/Bookify.ArchitectureTests` | layer and naming guarantees | build/test |

## MediatR licensing

MediatR's current licensing is not free. Do not add it to new code or new projects. `/migrate-off-mediatr` has already moved Bookify's CQRS pipeline to the reference style:

- project-owned `ICommand` / `IQuery` markers;
- project-owned `ICommandHandler` / `IQueryHandler` that return `Result`;
- Scrutor scanning + `services.Decorate(...)` for validation, logging, and caching;
- `IDomainEvent` + `IDomainEventHandler<T>` and an `IDomainEventsDispatcher` used by the outbox;
- controllers resolve handler interfaces directly instead of `ISender`.

`.claude/rules/messaging.md` loads on the relevant paths and flags new MediatR usage as a blocker.

## Union results (C# 15 / .NET 11)

`/migrate-to-union-results` has replaced the class with two unions:

```csharp
public union Result(Success, Error);
public union Result<T>(T, Error);
```

Pattern matching replaces `IsSuccess`/`Value`/`Error`; a `null` arm is required because a default union holds null. Three constraints from the verified .NET 11 behavior matter:

- Messaging is MediatR-free (`/migrate-off-mediatr` done); the decorators do not constrain `TResponse : Result`, so a struct union flows through them.
- Do not cache the union. System.Text.Json can serialize it but cannot deserialize a multi-object-case union without a custom classifier, so the caching decorator uses a `CachedSuccess<T>` envelope.
- Unions are structs without synthesized equality, so `Result.cs` overrides `Equals`/`GetHashCode`/`==`/`!=` (and implements `IEquatable<T>`) to satisfy `CA1815`. `CA1508` is disabled in `.editorconfig` with a documented reason: the analyzer reports every union case pattern as dead code.

`Result<Error>` is a compile error (CS0457) and `Result<object>` overlaps the error case — avoid success types that are `Error` or a base of it.

Migration order: `/upgrade-dotnet` → `/migrate-off-mediatr` → `/migrate-to-union-results`. All three are complete.

## Target framework

All projects target `net11.0` (C# 15), pinned to SDK `11.0.100` through `global.json`. Rules still say to read the declared TFM and stay within it, and the `csharp-standards` catalog covers C# 12–15 with C# 15 as the current default. If the solution is retargeted again, update the csproj files plus the target-framework notes in `CLAUDE.md` and `csharp-standards`.

Use `/upgrade-dotnet` for the migration itself. It covers the SDK pin, all nine project targets, package families (including the MediatR and FluentAssertions licensing traps), Docker images, the `docker-compose.dcproj` audit trap, migrations, tests, and the workflow files that must be updated afterward.

Only `.claude/rules/csharp.md` and `.claude/rules/messaging.md` use `paths` (the rules loader supports it). Skills here are selected by description or `/name`; keep their descriptions trigger-rich.

## Customizing

Each skill is a plain `SKILL.md` plus optional `references/`. If the stack changes (for example MediatR is replaced, or the API moves to minimal endpoints), edit the templates once and future work follows. Keep project facts in `CLAUDE.md`, short musts in rules, and long procedures in skills.
