using System.Text.Json.Serialization;

namespace Bookify.Api.Controllers.Bookings;

public sealed record ReserveBookingRequest(
    [property: JsonRequired] Guid ApartmentId,
    [property: JsonRequired] Guid UserId,
    [property: JsonRequired] DateOnly StartDate,
    [property: JsonRequired] DateOnly EndDate);
