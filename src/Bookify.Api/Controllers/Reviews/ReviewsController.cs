using Asp.Versioning;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Reviews.AddReview;
using Bookify.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookify.Api.Controllers.Reviews;

[Authorize]
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/reviews")]
public class ReviewsController : ControllerBase
{
    private readonly ICommandHandler<AddReviewCommand> _addReviewHandler;

    public ReviewsController(ICommandHandler<AddReviewCommand> addReviewHandler)
    {
        _addReviewHandler = addReviewHandler;
    }

    [HttpPost]
    public async Task<IActionResult> AddReview(AddReviewRequest request, CancellationToken cancellationToken)
    {
        AddReviewCommand command = request.ToCommand();

        Result result = await _addReviewHandler.Handle(command, cancellationToken);

        return result switch
        {
            Success => Ok(),
            Error error => BadRequest(error),
            null => BadRequest(Error.NullValue)
        };
    }
}
