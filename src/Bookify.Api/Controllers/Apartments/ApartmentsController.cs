using Asp.Versioning;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Apartments.SearchApartments;
using Bookify.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookify.Api.Controllers.Apartments;

[Authorize]
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/apartments")]
public class ApartmentsController : ControllerBase
{
    private readonly IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>> _searchApartmentsHandler;

    public ApartmentsController(
        IQueryHandler<SearchApartmentsQuery, IReadOnlyList<ApartmentResponse>> searchApartmentsHandler)
    {
        _searchApartmentsHandler = searchApartmentsHandler;
    }

    [HttpGet]
    public async Task<IActionResult> SearchApartments(
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
    {
        var query = new SearchApartmentsQuery(startDate, endDate);

        Result<IReadOnlyList<ApartmentResponse>> result = await _searchApartmentsHandler.Handle(
            query,
            cancellationToken);

        return result switch
        {
            IReadOnlyList<ApartmentResponse> apartments => Ok(apartments),
            Error error => BadRequest(error),
            null => BadRequest(Error.NullValue)
        };
    }
}
