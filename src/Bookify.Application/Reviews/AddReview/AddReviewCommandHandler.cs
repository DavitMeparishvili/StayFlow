using Bookify.Application.Abstractions.Clock;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using Bookify.Domain.Reviews;

namespace Bookify.Application.Reviews.AddReview;

internal sealed class AddReviewCommandHandler : ICommandHandler<AddReviewCommand>
{
    private readonly IBookingRepository _bookingRepository;
    private readonly IReviewRepository _reviewRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _dateTimeProvider;

    public AddReviewCommandHandler(
        IBookingRepository bookingRepository,
        IReviewRepository reviewRepository,
        IUnitOfWork unitOfWork,
        IDateTimeProvider dateTimeProvider)
    {
        _bookingRepository = bookingRepository;
        _reviewRepository = reviewRepository;
        _unitOfWork = unitOfWork;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result> Handle(AddReviewCommand request, CancellationToken cancellationToken)
    {
        Booking? booking = await _bookingRepository.GetByIdAsync(request.BookingId, cancellationToken);

        if (booking is null)
        {
            return BookingErrors.NotFound;
        }

        Result<Rating> ratingResult = Rating.Create(request.Rating);

        if (ratingResult is not Rating rating)
        {
            return ratingResult is Error ratingError ? ratingError : Error.NullValue;
        }

        Result<Review> reviewResult = Review.Create(
            booking,
            rating,
            new Comment(request.Comment),
            _dateTimeProvider.UtcNow);

        if (reviewResult is not Review review)
        {
            return reviewResult is Error reviewError ? reviewError : Error.NullValue;
        }

        _reviewRepository.Add(review);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Success.Value;
    }
}
