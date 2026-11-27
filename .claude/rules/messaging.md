---
paths:
  - "src/Bookify.Application/**/*.cs"
  - "src/Bookify.Domain/**/*.cs"
  - "src/Bookify.Api/Controllers/**/*.cs"
  - "src/Bookify.Infrastructure/Outbox/**/*.cs"
  - "src/Bookify.Infrastructure/DependencyInjection.cs"
---

# Messaging: custom CQRS, no MediatR

MediatR is no longer free. Do not add new MediatR packages or types: `IRequest`, `IRequestHandler`, `INotification`, `INotificationHandler`, `ISender`, `IPublisher`, `IPipelineBehavior`, `AddMediatR`, `MediatR.Contracts`.

**Target style** (from the `clean-architecture` reference):

- `ICommand` / `ICommand<TResponse>` and `IQuery<TResponse>` are project-owned marker interfaces in `Application.Abstractions.Messaging` — no base interface from a library.
- `ICommandHandler<TCommand>` / `ICommandHandler<TCommand, TResponse>` / `IQueryHandler<TQuery, TResponse>` are project-owned and return `Result` / `Result<T>`.
- Handlers are `internal sealed`, discovered by **Scrutor** assembly scanning, and wrapped by **decorators** (`Validation`, `Logging`, optional `Caching`) registered with `services.Decorate(...)`.
- Controllers resolve the handler interface directly from DI (`ICommandHandler<X, Y>`); no `ISender`.
- Domain events use `IDomainEvent` (marker) and `IDomainEventHandler<T>`; the outbox dispatches through a project-owned `IDomainEventsDispatcher`, not `IPublisher`.

**Current state:** the MediatR migration is complete (see `/migrate-off-mediatr`); both packages are gone. Every slice must follow this shape — there is no transitional `ISender`/`IPublisher` path anymore.

Full replacement code lives in `/migrate-off-mediatr` → `references/`. External model (outside Bookify): `clean-architecture/src/Application/DependencyInjection.cs`, `clean-architecture/src/Application/Abstractions/Behaviors/`, `clean-architecture/src/Infrastructure/DomainEvents/`, `clean-architecture/src/Web.Api/Endpoints/Todos/Create.cs`.
