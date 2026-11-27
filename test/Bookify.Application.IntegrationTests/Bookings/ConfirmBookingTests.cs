using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Bookings.ConfirmBooking;
using Bookify.Application.IntegrationTests.Infrastructure;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using FluentAssertions;

namespace Bookify.Application.IntegrationTests.Bookings;

public class ConfirmBookingTests : BaseIntegrationTest
{
    private static readonly Guid BookingId = Guid.NewGuid();

    public ConfirmBookingTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task ConfirmBooking_ShouldReturnFailure_WhenBookingIsNotFound()
    {
        // Arrange
        var command = new ConfirmBookingCommand(BookingId);

        // Act
        ICommandHandler<ConfirmBookingCommand> handler = GetHandler<ICommandHandler<ConfirmBookingCommand>>();

        Result result = await handler.Handle(command, default);

        // Assert
        Error error = ResultAssertions.AssertFailure(result);

        error.Should().Be(BookingErrors.NotFound);
    }
}
