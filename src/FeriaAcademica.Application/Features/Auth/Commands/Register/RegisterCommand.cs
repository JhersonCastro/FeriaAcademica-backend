using Mediator;

namespace FeriaAcademica.Application.Features.Auth.Commands.Register;

/// <summary>Open sign-up: the account is active at once and has no roles in any event.</summary>
public sealed record RegisterCommand(string? FullName, string? Email, string? Password) : ICommand<Guid>;
