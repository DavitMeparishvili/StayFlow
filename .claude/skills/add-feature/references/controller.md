# Controller Templates

One controller per feature in `src/Bookify.Api/Controllers/{Feature}/{Feature}Controller.cs`; request body records in the same folder. Controllers are thin: bind, call the handler, translate.

**Target style:** resolve the specific `ICommandHandler<...>` / `IQueryHandler<...>` interfaces in the constructor. This mirrors the `clean-architecture` reference, which resolves the handler per endpoint. Until `/migrate-off-mediatr` lands, keep the existing `ISender` shape; never add new MediatR types.

Post-union (`/migrate-to-union-results`): replace every `result.IsSuccess` / `result.IsFailure` / `result.Error` with a `switch` over the case type, `Error`, and `null`; the union has no `Error` property and its `Value` is `object?`.

## Feature controller (target)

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

        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> ReserveBooking(
        ReserveBookingRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReserveBookingCommand(
            request.ApartmentId,
            request.UserId,
            request.StartDate,
            request.EndDate);

        Result<Guid> result = await _reserveBookingHandler.Handle(command, cancellationToken);

        if (result.IsFailure)
        {
            return BadRequest(result.Error);
        }

        return CreatedAtAction(nameof(GetBooking), new { id = result.Value }, result.Value);
    }

    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> CancelBooking(Guid id, CancellationToken cancellationToken)
    {
        Result result = await _cancelBookingHandler.Handle(
            new CancelBookingCommand(id),
            cancellationToken);

        return result.IsFailure ? BadRequest(result.Error) : NoContent();
    }
}
```

The handler interface is public even though the implementation is internal, so constructor injection compiles. Inject the interface, never the concrete handler class.

## Transitional controller (MediatR still present)

Only while `/migrate-off-mediatr` is pending. Keep the existing shape and do not add MediatR types to new files beyond the `ISender` already used by the controller:

```csharp
private readonly ISender _sender;

// ...
Result<BookingResponse> result = await _sender.Send(new GetBookingQuery(id), cancellationToken);
```

## Request records

```csharp
namespace Bookify.Api.Controllers.Bookings;

public sealed record ReserveBookingRequest(
    Guid ApartmentId,
    Guid UserId,
    DateOnly StartDate,
    DateOnly EndDate);
```

## Rules

- Routes are lowercase and plural under `api/v{version:apiVersion}/`; no leading slash.
- Match the existing route style (`{id}`, not `{id:guid}`) unless you are deliberately tightening a route.
- `[Authorize]` at class level for feature controllers (Bookings/Apartments/Reviews). `UsersController` uses per-action `[HasPermission]` / `[AllowAnonymous]`; follow that pattern for auth endpoints.
- Translate results explicitly to the endpoint's semantics; there is no global `Error`-to-status mapper. `NotFound()` for a missing read, `BadRequest(result.Error)` for a rejected command, `Unauthorized(result.Error)` for a failed login. `Bookings` uses `CreatedAtAction` when the command returns an id; `Users` returns `Ok(result.Value)` — match the nearest controller.
- Name the action after the use case (`CancelBooking`), not `Post` or `Update`.
- No repositories, `DbContext`, business rules, or domain-event publishing in the controller.
- New permission/role constants go in `Controllers/Permissions.cs` / `Controllers/Roles.cs`.
- New API version constants go in `Controllers/ApiVersions.cs`; do not hardcode `"1"` in a route.
