using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Bookings.GetBooking;
using Bookify.Application.IntegrationTests.Infrastructure;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using FluentAssertions;

namespace Bookify.Application.IntegrationTests.Bookings;

public class GetBookingTests : BaseIntegrationTest
{
    private static readonly Guid BookingId = Guid.NewGuid();

    public GetBookingTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task GetBooking_ShouldReturnFailure_WhenBookingIsNotFound()
    {
        // Arrange
        var query = new GetBookingQuery(BookingId);

        // Act
        IQueryHandler<GetBookingQuery, BookingResponse> handler =
            GetHandler<IQueryHandler<GetBookingQuery, BookingResponse>>();

        Result<BookingResponse> result = await handler.Handle(query, default);

        // Assert
        Error error = ResultAssertions.AssertFailure(result);

        error.Should().Be(BookingErrors.NotFound);
    }
}
