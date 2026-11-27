using Asp.Versioning;
using Bookify.Application.Abstractions.Messaging;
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

    public BookingsController(
        ICommandHandler<ReserveBookingCommand, Guid> reserveBookingHandler,
        IQueryHandler<GetBookingQuery, BookingResponse> getBookingHandler)
    {
        _reserveBookingHandler = reserveBookingHandler;
        _getBookingHandler = getBookingHandler;
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBooking(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetBookingQuery(id);

        Result<BookingResponse> result = await _getBookingHandler.Handle(query, cancellationToken);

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
}
