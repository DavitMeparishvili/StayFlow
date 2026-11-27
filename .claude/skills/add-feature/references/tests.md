# Test Templates

Bookify has five test projects:

| Project | Purpose |
|---|---|
| `test/Bookify.Domain.UnitTests` | Domain rules, value objects, domain events |
| `test/Bookify.Application.UnitTests` | Handlers with mocked repositories/`IUnitOfWork`; validators |
| `test/Bookify.Application.IntegrationTests` | `GetHandler<T>()` against real PostgreSQL, Redis, and Keycloak containers |
| `test/Bookify.Api.FunctionalTests` | HTTP over `WebApplicationFactory` with the real auth flow |
| `test/Bookify.ArchitectureTests` | Layer, naming, visibility, and entity-shape guarantees |

Stack: xUnit + FluentAssertions + NSubstitute. Global usings only include `Xunit`; import `FluentAssertions` / `NSubstitute` explicitly. Integration and functional tests need Docker (Testcontainers).

Messaging style: resolve project-owned handler interfaces directly. There is no `ISender`; MediatR has been removed.

Results are C# 15 unions: assert with `ResultAssertions.AssertSuccess` / `AssertFailure` switch helpers (one `ResultAssertions.cs` in `Bookify.Application.UnitTests` and one in `Bookify.Application.IntegrationTests`). `.Value` is `object?` and `.Error` does not exist on the union.

## Handler unit tests

`test/Bookify.Application.UnitTests/{Feature}/{UseCase}Tests.cs`. Bookify names the class after the use case (for example `ReserveBookingTests`), not `...HandlerTests`. Note: `ConfirmBookingTests` exists today only under `test/Bookify.Application.IntegrationTests/Bookings/`; the example below is the unit-test shape to create, not a file that already exists.

```csharp
using Bookify.Application.Abstractions.Caching;
using Bookify.Application.Abstractions.Clock;
using Bookify.Application.Bookings.ConfirmBooking;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using FluentAssertions;
using NSubstitute;

namespace Bookify.Application.UnitTests.Bookings;

public class ConfirmBookingTests
{
    private readonly ConfirmBookingCommandHandler _handler;
    private readonly IBookingRepository _bookingRepositoryMock;
    private readonly IUnitOfWork _unitOfWorkMock;

    public ConfirmBookingTests()
    {
        _bookingRepositoryMock = Substitute.For<IBookingRepository>();
        _unitOfWorkMock = Substitute.For<IUnitOfWork>();

        IDateTimeProvider dateTimeProviderMock = Substitute.For<IDateTimeProvider>();
        dateTimeProviderMock.UtcNow.Returns(DateTime.UtcNow);

        _handler = new ConfirmBookingCommandHandler(
            dateTimeProviderMock,
            _bookingRepositoryMock,
            _unitOfWorkMock,
            Substitute.For<ICacheService>());
    }

    [Fact]
    public async Task Handle_Should_ReturnFailure_WhenBookingIsNull()
    {
        // Arrange
        _bookingRepositoryMock
            .GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((Booking?)null);

        // Act
        Result result = await _handler.Handle(
            new ConfirmBookingCommand(Guid.NewGuid()),
            CancellationToken.None);

        // Assert
        Error error = ResultAssertions.AssertFailure(result);

        error.Should().Be(BookingErrors.NotFound);
    }
}
```

Cover every failure branch plus the happy path. Assert the exact domain error (`ResultAssertions.AssertFailure(result).Should().Be(...)`) and verify persistence/interactions (`_bookingRepositoryMock.Received(1).Add(...)`, `await _unitOfWorkMock.Received(1).SaveChangesAsync(...)`). Reuse the `ApartmentData` / `UserData` factories instead of rebuilding aggregates.

## Validator tests

`test/Bookify.Application.UnitTests/{Feature}/{UseCase}ValidatorTests.cs`. Validators are internal; `InternalsVisibleTo` exposes them to the test project.

```csharp
using Bookify.Application.Bookings.ReserveBooking;
using FluentValidation.TestHelper;

namespace Bookify.Application.UnitTests.Bookings;

public class ReserveBookingCommandValidatorTests
{
    private readonly ReserveBookingCommandValidator _validator = new();

    [Fact]
    public void Validator_Should_HaveError_WhenUserIdIsEmpty()
    {
        // Arrange
        var command = new ReserveBookingCommand(
            Guid.NewGuid(),
            Guid.Empty,
            new DateOnly(2024, 1, 1),
            new DateOnly(2024, 1, 10));

        // Act
        TestValidationResult<ReserveBookingCommand> result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(c => c.UserId);
    }
}
```

Cover one failing case per rule plus a fully valid command (`ShouldNotHaveAnyValidationErrors`).

## Domain tests

`test/Bookify.Domain.UnitTests/{Feature}/{Entity}Tests.cs`. Inherit `BaseTest` to use `AssertDomainEventWasPublished<T>`.

```csharp
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using Bookify.Domain.Bookings.Events;
using Bookify.Domain.UnitTests.Infrastructure;
using FluentAssertions;

namespace Bookify.Domain.UnitTests.Bookings;

public class BookingTests : BaseTest
{
    [Fact]
    public void Confirm_Should_RaiseBookingConfirmedDomainEvent()
    {
        // Arrange
        Booking booking = /* build a reserved booking */;

        // Act
        Result result = booking.Confirm(DateTime.UtcNow);

        // Assert
        (result is Success).Should().BeTrue();

        BookingConfirmedDomainEvent domainEvent =
            AssertDomainEventWasPublished<BookingConfirmedDomainEvent>(booking);

        domainEvent.BookingId.Should().Be(booking.Id);
    }
}
```

## Integration tests

`test/Bookify.Application.IntegrationTests/{Feature}/{UseCase}Tests.cs`. Inherit `BaseIntegrationTest` (backed by Testcontainers). The target base exposes `DbContext` and `GetHandler<T>()`; resolve the handler interface explicitly and call `Handle` — never the concrete handler class.

```csharp
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Bookings.ConfirmBooking;
using Bookify.Application.IntegrationTests.Infrastructure;
using Bookify.Domain.Abstractions;
using Bookify.Domain.Bookings;
using FluentAssertions;

namespace Bookify.Application.IntegrationTests.Bookings;

public class ConfirmBookingTests : BaseIntegrationTest
{
    public ConfirmBookingTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task ConfirmBooking_ShouldReturnFailure_WhenBookingIsNotFound()
    {
        // Arrange
        var command = new ConfirmBookingCommand(Guid.NewGuid());
        ICommandHandler<ConfirmBookingCommand> handler =
            GetHandler<ICommandHandler<ConfirmBookingCommand>>();

        // Act
        Result result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Error error = ResultAssertions.AssertFailure(result);

        error.Should().Be(BookingErrors.NotFound);
    }
}
```

Seed state through `DbContext` when the slice needs an existing aggregate, then assert persisted state by re-reading it.

## Functional tests

`test/Bookify.Api.FunctionalTests/{Feature}/{Feature}Tests.cs`. Inherit `BaseFunctionalTest`; use `HttpClient` and `GetAccessToken()` for authenticated calls.

```csharp
using System.Net;
using Bookify.Api.FunctionalTests.Infrastructure;
using FluentAssertions;

namespace Bookify.Api.FunctionalTests.Bookings;

public class BookingsTests : BaseFunctionalTest
{
    public BookingsTests(FunctionalTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task GetBooking_ShouldReturnUnauthorized_WhenAccessTokenIsMissing()
    {
        // Act
        HttpResponseMessage response =
            await HttpClient.GetAsync($"api/v1/bookings/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
```

Minimum coverage for a new route family: unauthenticated → 401, happy path → observable state via a follow-up GET, and a failure translation (404/400) where the handler has failure paths.

## Run

```bash
dotnet build Bookify.sln
dotnet test Bookify.sln
```

Docker must be running for integration and functional tests. Architecture tests fail the build on layer/naming violations — fix the code, never the test.
