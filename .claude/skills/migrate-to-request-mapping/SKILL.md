---
name: migrate-to-request-mapping
description: Use when replacing inline `new {X}Command(request.Field, ...)` construction in Bookify controllers with explicit request-to-command extension methods, when adding a request-to-command mapping without AutoMapper or Mapster, or when deciding where request mapping belongs.
argument-hint: [optional scope, e.g. "all controllers" or one feature]
---

# Migrate Bookify to explicit request mapping

Bookify maps API request records to Application commands explicitly: no AutoMapper, Mapster, or other mapping library. The mapping is an extension method **on the request record**, defined in `Bookify.Api`.

## End state

`src/Bookify.Api/Controllers/Users/RegisterUserRequestExtensions.cs`:

```csharp
using Bookify.Application.Users.RegisterUser;

namespace Bookify.Api.Controllers.Users;

internal static class RegisterUserRequestExtensions
{
    public static RegisterUserCommand ToCommand(this RegisterUserRequest request)
    {
        return new RegisterUserCommand(
            Email: request.Email,
            FirstName: request.FirstName,
            LastName: request.LastName,
            Password: request.Password);
    }
}
```

Controller action:

```csharp
[AllowAnonymous]
[HttpPost("register")]
public async Task<IActionResult> Register(
    RegisterUserRequest request,
    CancellationToken cancellationToken)
{
    RegisterUserCommand command = request.ToCommand();

    Result<Guid> result = await _registerUserHandler.Handle(command, cancellationToken);

    return result switch
    {
        Guid id => Ok(id),
        Error error => BadRequest(error),
        null => BadRequest(Error.NullValue)
    };
}
```

Named constructor arguments are deliberate: if the command's field order changes, the mapping fails to compile instead of silently swapping two same-typed properties (`FirstName`/`LastName`, `StartDate`/`EndDate`).

## Which type is extended

| Option | Result |
|---|---|
| `this RegisterUserRequest`, defined in `Bookify.Api` | **Use this.** Api → Application is the allowed direction. |
| `RegisterUserCommand.From(request)` or an extension on the command | Application must know the Api request type → breaks `ApplicationLayer_ShouldNotHaveDependencyOn_PresentationLayer`. |
| Mapping helper in `Bookify.Application` | Same layer violation; the Application project cannot reference Api request types at all. |
| AutoMapper / Mapster / a mapping profile | Forbidden. The point is explicit, greppable code. |

Extending the request also makes the mapping discoverable: with a request in hand, `request.ToCommand()` is the obvious call, and the file sits beside the DTO.

## Placement and naming

- File: `src/Bookify.Api/Controllers/{Feature}/{Request}Extensions.cs`, same namespace as the request record.
- Class: `internal static class {Request}Extensions`. `internal` because it is an Api implementation detail; nothing outside the assembly consumes it.
- One extension class per request. Do not aggregate into `UserMappingExtensions` or a shared `Mapping/` folder; a new request should add a file, not edit a shared one.
- Method: `ToCommand()`, with an explicit `public` modifier — `IDE0040` is an error in this repo, so `static` alone fails the build. Overloads across different receiver types are fine. If one request ever maps to two commands, that overload becomes ambiguous (CS0121) — rename that one to `To{UseCase}Command()`.
- The controller needs no new `using`: the extension lives in the controller's namespace. If the request record moves, move its extensions file with it.
- Pass constructor arguments by name.

## Mapping contract

The method is a pure field copy. It must not:

- validate or reject input — `{Command}Validator` and the validation decorator own shape checks;
- normalize (trim, lowercase, parse) — do it where the invariant belongs;
- resolve identity or time (`IUserContext`, `IDateTimeProvider`) — handlers already inject these;
- perform lookups, authorization, or defaults that depend on services;
- hide dropped fields. If a request field is transport-only (confirmation password, captcha), dropping it here is correct when a validator already checks it; otherwise add the check to the validator.

Preserve nullability exactly; do not coalesce or use `!`. Do not copy `[JsonRequired]` or other serialization attributes to the command.

## Inventory (current Bookify)

```bash
grep -rn "new [A-Za-z]*Command(" src/Bookify.Api --include="*.cs"
```

The four request-to-command pairs:

| Request | Command | Controller |
|---|---|---|
| `RegisterUserRequest` | `RegisterUserCommand` | `UsersController.Register` |
| `LogInUserRequest` | `LogInUserCommand` | `UsersController.LogIn` |
| `ReserveBookingRequest` | `ReserveBookingCommand` | `BookingsController.ReserveBooking` |
| `AddReviewRequest` | `AddReviewCommand` | `ReviewsController.AddReview` |

Leave these inline — they bind route or scalar values and have no request record:

- `new GetLoggedInUserQuery()` — no input
- `new GetBookingQuery(id)` — route id
- `new SearchApartmentsQuery(startDate, endDate)` — query-string scalars

Do not invent request records just to use the extension pattern.

## Steps

1. Run the inventory grep; list every `new {Command}(request...)` in a controller. Ignore query constructions from route/scalar values.
2. For each pair, create `{Request}Extensions.cs` beside the request record with one `ToCommand()` method. Copy the fields explicitly, with named arguments.
3. Replace the inline construction with an explicitly typed assignment: `{Command} command = request.ToCommand();`. `var` is an `IDE0008` error here because an extension call's return type is not apparent. Keep the controller's existing `using` for the command — the handler generic still names it.
4. Build: `dotnet build Bookify.sln`. Mapping errors are compile-time; nothing is registered in DI.
5. Test: `dotnet test Bookify.sln` (Docker). Functional tests cover register and login end to end; `AddReview` and `ReserveBooking` have handler tests only, not endpoint tests. No dedicated mapping test is needed for a pure copy — add one only if the mapping drops or transforms a field in a non-obvious way.
6. Update the templates so new slices follow the convention:
   - `.claude/skills/add-feature/references/controller.md` — request mapping section and action template
   - `CLAUDE.md` Conventions — the request-mapping line
   - `.claude/skills/ca-review/SKILL.md` when it lists controller checks
   - Confirm the rows in `.claude/skills/README.md` and the `CLAUDE.md` skills table point at this skill

## Pitfalls

- **Extending the command** or adding `RegisterUserCommand.From(request)` — layer violation; the build and `LayerTests` catch it.
- **A mapping library or a registry** — no AutoMapper/Mapster, no `IMapper` abstraction, no generic `ToCommand<T>` built on reflection.
- **Positional arguments after a reorder** — two same-typed fields swap silently. Use named arguments.
- **`var` at the call site** — `csharp_style_var_when_type_is_apparent = true:error` makes `var command = request.ToCommand();` an `IDE0008` build error. Declare `{Command} command = ...`.
- **Doing work in the mapping** — validation, trimming, `DateTime.UtcNow`, and `IUserContext` lookups belong to validators and handlers.
- **Creating request records for route ids** — `GetBooking(Guid id)` stays `new GetBookingQuery(id)`.
- **Aggregating mappings per feature** — keep one file per request; shared files invite namespace and merge problems.
- **Changing behavior while migrating** — this is a mechanical refactor; status codes, validators, and handler logic stay untouched.

## Verification

- `grep -rn "new [A-Za-z]*Command(" src/Bookify.Api --include="*.cs"` shows no `new ...Command(request...)` site for a migrated pair. When migrating one slice at a time, the other pairs still match — that is expected, not a failure.
- `dotnet build Bookify.sln` is warning-free (`TreatWarningsAsErrors`).
- `dotnet test Bookify.sln` passes. Register and login are covered end to end; the `AddReview` and `ReserveBooking` mappings have no endpoint test, so the warning-free build plus review is their only gate.
- Architecture tests still pass — the new types are internal and live in Api.
