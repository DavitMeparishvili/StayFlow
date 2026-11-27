using Bookify.Application.Reviews.AddReview;

namespace Bookify.Api.Controllers.Reviews;

internal static class AddReviewRequestExtensions
{
    public static AddReviewCommand ToCommand(this AddReviewRequest request)
    {
        return new AddReviewCommand(
            BookingId: request.BookingId,
            Rating: request.Rating,
            Comment: request.Comment);
    }
}
