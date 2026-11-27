using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Apartments.SearchApartments;
using Bookify.Application.IntegrationTests.Infrastructure;
using Bookify.Domain.Abstractions;
using FluentAssertions;

namespace Bookify.Application.IntegrationTests.Apartments;

public class SearchApartmentsTests : BaseIntegrationTest
{
    public SearchApartmentsTests(IntegrationTestWebAppFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task SearchApartments_ShouldReturnEmptyList_WhenDateRangeInvalid()
    {
        // Arrange
        var query = new SearchApartmentsQuery(new DateOnly(2024, 1, 10), new DateOnly(2024, 1, 1));

        // Act
        IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>> handler =
            GetHandler<IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>>>();

        Result<IReadOnlyList<ApartmentResponse>> result = await handler.Handle(query, default);

        // Assert
        IReadOnlyList<ApartmentResponse> apartments = ResultAssertions.AssertSuccess(result);

        apartments.Should().BeEmpty();
    }

    [Fact]
    public async Task SearchApartments_ShouldReturnApartments_WhenDateRangeIsValid()
    {
        // Arrange
        var query = new SearchApartmentsQuery(new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        // Act
        IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>> handler =
            GetHandler<IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>>>();

        Result<IReadOnlyList<ApartmentResponse>> result = await handler.Handle(query, default);

        // Assert
        IReadOnlyList<ApartmentResponse> apartments = ResultAssertions.AssertSuccess(result);

        apartments.Should().NotBeEmpty();
    }
}
