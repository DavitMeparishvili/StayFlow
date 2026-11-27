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
