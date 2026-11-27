---
paths:
  - "src/Bookify.Application/**/*.cs"
  - "src/Bookify.Domain/**/*.cs"
  - "src/Bookify.Api/Controllers/**/*.cs"
  - "src/Bookify.Infrastructure/Outbox/**/*.cs"
  - "src/Bookify.Infrastructure/DependencyInjection.cs"
---

# Messaging: custom CQRS, no MediatR

MediatR is no longer free. Do not add or reference MediatR packages or types: `IRequest`, `IRequestHandler`, `INotification`, `INotificationHandler`, `ISender`, `IPublisher`, `IPipelineBehavior`, `AddMediatR`, `MediatR.Contracts`.

**Target style** (from the `clean-architecture` reference):

- `ICommand` / `ICommand<TResponse>` and `IQuery<TResponse>` are project-owned marker interfaces in `Application.Abstractions.Messaging` — no base interface from a library.
- `ICommandHandler<TCommand>` / `ICommandHandler<TCommand, TResponse>` / `IQueryHandler<TQuery, TResponse>` are project-owned and return `Result` / `Result<T>`.
- Handlers are `internal sealed`, discovered by **Scrutor** assembly scanning, and wrapped by **decorators** (`Validation`, `Logging`, optional `Caching`) registered with `services.Decorate(...)`.
- Controllers resolve the handler interface directly from DI (`ICommandHandler<X, Y>`); no `ISender`.
- Domain events use `IDomainEvent` (marker) and `IDomainEventHandler<T>`; the outbox dispatches through a project-owned `IDomainEventsDispatcher`, not `IPublisher`.

**Current state:** Bookify's shared abstractions still derive from MediatR. Run `/migrate-off-mediatr` before adding new messaging code. If the migration has not landed, do not introduce new MediatR types; keep edits inside the existing interfaces and flag the migration as the next step.

Reference implementation:
`file:///c:/Users/mefar/Downloads/clean-architecture/src/Application/DependencyInjection.cs`,
`.../src/Application/Abstractions/Behaviors/`,
`.../src/Infrastructure/DomainEvents/`,
`.../src/Web.Api/Endpoints/Todos/Create.cs`.
