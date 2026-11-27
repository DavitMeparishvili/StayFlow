using Bookify.Application.Users.LogInUser;

namespace Bookify.Api.Controllers.Users;

internal static class LogInUserRequestExtensions
{
    public static LogInUserCommand ToCommand(this LogInUserRequest request)
    {
        return new LogInUserCommand(
            Email: request.Email,
            Password: request.Password);
    }
}
