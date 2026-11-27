# Controller Templates

One controller per feature in `src/Bookify.Api/Controllers/{Feature}/{Feature}Controller.cs`; request body records in the same folder. Controllers are thin: bind, call the handler, translate.

**Style:** resolve the specific `ICommandHandler<...>` / `IQueryHandler<...>` interfaces in the constructor. This mirrors the `clean-architecture` reference, which resolves the handler per endpoint. There is no `ISender`; MediatR has been removed.

Results are C# 15 unions: translate every result with an exhaustive `switch` over the success type, `Error`, and `null`. The union has no `Error` property and its `Value` is `object?`, so never use `IsSuccess`/`IsFailure`/`result.Value` in a controller.

## Feature controller

```csharp
using Asp.Versioning;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Bookings.CancelBooking;
using Bookify.Application.Bookings.GetBooking;
using Bookify.Application.Bookings.ReserveBooking;
using Bookify.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookify.Api.Controllers.Bookings;

[Authorize]
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/bookings")]
public class BookingsController : ControllerBase
{
    private readonly ICommandHandler<ReserveBookingCommand, Guid> _reserveBookingHandler;
    private readonly IQueryHandler<GetBookingQuery, BookingResponse> _getBookingHandler;
    private readonly ICommandHandler<CancelBookingCommand> _cancelBookingHandler;

    public BookingsController(
        ICommandHandler<ReserveBookingCommand, Guid> reserveBookingHandler,
        IQueryHandler<GetBookingQuery, BookingResponse> getBookingHandler,
        ICommandHandler<CancelBookingCommand> cancelBookingHandler)
    {
        _reserveBookingHandler = reserveBookingHandler;
        _getBookingHandler = getBookingHandler;
        _cancelBookingHandler = cancelBookingHandler;
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBooking(Guid id, CancellationToken cancellationToken)
    {
        Result<BookingResponse> result = await _getBookingHandler.Handle(
            new GetBookingQuery(id),
            cancellationToken);

        return result switch
        {
            BookingResponse booking => Ok(booking),
            Error error => NotFound(error),
            null => NotFound()
        };
    }

    [HttpPost]
    public async Task<IActionResult> ReserveBooking(
        ReserveBookingRequest request,
        CancellationToken cancellationToken)
    {
        ReserveBookingCommand command = request.ToCommand();

        Result<Guid> result = await _reserveBookingHandler.Handle(command, cancellationToken);

        return result switch
        {
            Guid id => CreatedAtAction(nameof(GetBooking), new { id }, id),
            Error error => BadRequest(error),
            null => BadRequest(Error.NullValue)
        };
    }

    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> CancelBooking(Guid id, CancellationToken cancellationToken)
    {
        Result result = await _cancelBookingHandler.Handle(
            new CancelBookingCommand(id),
            cancellationToken);

        return result switch
        {
            Success => NoContent(),
            Error error => BadRequest(error),
            null => BadRequest(Error.NullValue)
        };
    }
}
```

The handler interface is public even though the implementation is internal, so constructor injection compiles. Inject the interface, never the concrete handler class.

## Request records

```csharp
namespace Bookify.Api.Controllers.Bookings;

public sealed record ReserveBookingRequest(
    Guid ApartmentId,
    Guid UserId,
    DateOnly StartDate,
    DateOnly EndDate);
```

## Request mapping

Each request record gets a sibling `{Request}Extensions.cs` in the same folder and namespace with one pure `ToCommand()` extension. The request is the receiver — never add a factory to the command and never put the mapping in Application. Use named arguments so a field reorder fails to compile, and declare the command type explicitly at the call site (`var` fails `IDE0008` for an extension-call return).

```csharp
using Bookify.Application.Bookings.ReserveBooking;

namespace Bookify.Api.Controllers.Bookings;

internal static class ReserveBookingRequestExtensions
{
    public static ReserveBookingCommand ToCommand(this ReserveBookingRequest request)
    {
        return new ReserveBookingCommand(
            ApartmentId: request.ApartmentId,
            UserId: request.UserId,
            StartDate: request.StartDate,
            EndDate: request.EndDate);
    }
}
```

## Rules

- Routes are lowercase and plural under `api/v{version:apiVersion}/`; no leading slash.
- Match the existing route style (`{id}`, not `{id:guid}`) unless you are deliberately tightening a route.
- `[Authorize]` at class level for feature controllers (Bookings/Apartments/Reviews). `UsersController` uses per-action `[HasPermission]` / `[AllowAnonymous]`; follow that pattern for auth endpoints.
- Translate results explicitly to the endpoint's semantics; there is no global `Error`-to-status mapper. `NotFound(error)` for a missing read, `BadRequest(error)` for a rejected command, `Unauthorized(error)` for a failed login; include a `null` arm at every boundary. `Bookings` uses `CreatedAtAction` when the command returns an id; `Users` returns `Ok(value)` — match the nearest controller.
- Name the action after the use case (`CancelBooking`), not `Post` or `Update`.
- Map request records with `request.ToCommand()`; never construct a command inline from a request and never add a mapping library. `/migrate-to-request-mapping` migrates existing slices.
- No repositories, `DbContext`, business rules, or domain-event publishing in the controller.
- New permission/role constants go in `Controllers/Permissions.cs` / `Controllers/Roles.cs`.
- New API version constants go in `Controllers/ApiVersions.cs`; do not hardcode `"1"` in a route.
