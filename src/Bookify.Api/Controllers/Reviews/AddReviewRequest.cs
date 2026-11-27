using System.Text.Json.Serialization;

namespace Bookify.Api.Controllers.Reviews;

public sealed record AddReviewRequest(
    [property: JsonRequired] Guid BookingId,
    [property: JsonRequired] int Rating,
    string Comment);
