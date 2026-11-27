using Asp.Versioning;
using Bookify.Application.Abstractions.Messaging;
using Bookify.Application.Users.GetLoggedInUser;
using Bookify.Application.Users.LogInUser;
using Bookify.Application.Users.RegisterUser;
using Bookify.Domain.Abstractions;
using Bookify.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookify.Api.Controllers.Users;

[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/users")]
public class UsersController : ControllerBase
{
    private readonly IQueryHandler<GetLoggedInUserQuery, UserResponse> _getLoggedInUserHandler;
    private readonly ICommandHandler<RegisterUserCommand, Guid> _registerUserHandler;
    private readonly ICommandHandler<LogInUserCommand, AccessTokenResponse> _logInUserHandler;

    public UsersController(
        IQueryHandler<GetLoggedInUserQuery, UserResponse> getLoggedInUserHandler,
        ICommandHandler<RegisterUserCommand, Guid> registerUserHandler,
        ICommandHandler<LogInUserCommand, AccessTokenResponse> logInUserHandler)
    {
        _getLoggedInUserHandler = getLoggedInUserHandler;
        _registerUserHandler = registerUserHandler;
        _logInUserHandler = logInUserHandler;
    }

    [HttpGet("me")]
    [HasPermission(Permissions.UsersRead)]
    public async Task<IActionResult> GetLoggedInUser(CancellationToken cancellationToken)
    {
        var query = new GetLoggedInUserQuery();

        Result<UserResponse> result = await _getLoggedInUserHandler.Handle(query, cancellationToken);

        return result switch
        {
            UserResponse user => Ok(user),
            Error error => NotFound(error),
            null => NotFound()
        };
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        RegisterUserCommand command = request.ToCommand();

        Result<Guid> result = await _registerUserHandler.Handle(command, cancellationToken);

        return result switch
        {
            Guid id => Ok(id),
            Error error => BadRequest(error),
            null => BadRequest(Error.NullValue)
        };
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> LogIn(
        LogInUserRequest request,
        CancellationToken cancellationToken)
    {
        LogInUserCommand command = request.ToCommand();

        Result<AccessTokenResponse> result = await _logInUserHandler.Handle(command, cancellationToken);

        return result switch
        {
            AccessTokenResponse accessToken => Ok(accessToken),
            Error error => Unauthorized(error),
            null => BadRequest(Error.NullValue)
        };
    }
}
