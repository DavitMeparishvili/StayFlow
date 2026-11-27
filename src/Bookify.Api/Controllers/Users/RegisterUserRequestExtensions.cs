using Bookify.Application.Users.RegisterUser;

namespace Bookify.Api.Controllers.Users;

internal static class RegisterUserRequestExtensions
{
    public static RegisterUserCommand ToCommand(this RegisterUserRequest request)
    {
        return new RegisterUserCommand(
            Email: request.Email,
            FirstName: request.FirstName,
            LastName: request.LastName,
            Password: request.Password);
    }
}
