using FeriaAcademica.Application.Features.Users;
using FeriaAcademica.Domain.Users;
using Mediator;

namespace FeriaAcademica.Application.Features.Auth.Commands.Register;

internal sealed class RegisterHandler(IUserAccounts accounts) : ICommandHandler<RegisterCommand, Guid>
{
    public async ValueTask<Guid> Handle(RegisterCommand c, CancellationToken ct)
    {
        var email = UserInput.Email(c.Email);
        var profile = UserInput.Profile(c.FullName, null, null, null, null);
        var password = UserInput.Password(c.Password);   // the password policy is enforced by Identity when the account is created
        return await accounts.CreateAsync(email, profile, password, UserStatus.Active, ct);
    }
}
