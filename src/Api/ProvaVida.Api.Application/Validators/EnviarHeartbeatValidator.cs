using FluentValidation;
using ProvaVida.Api.Application.Commands;

namespace ProvaVida.Api.Application.Validators;

/// <summary>
/// Validador FluentValidation para o comando de envio de heartbeat.
/// </summary>
/// <remarks>
/// Valida campos obrigatórios e consistência dos dados (não pode ser futuro).
/// </remarks>
public class EnviarHeartbeatValidator : AbstractValidator<EnviarHeartbeatCommand>
{
    /// <summary>Inicializa as regras de validação.</summary>
    public EnviarHeartbeatValidator()
    {
        RuleFor(x => x.UsuarioId)
            .NotEmpty().WithMessage("UsuarioId é obrigatório.");

        RuleFor(x => x.RecebidoEm)
            .NotEmpty().WithMessage("RecebidoEm é obrigatório.")
            .LessThanOrEqualTo(DateTime.UtcNow).WithMessage("RecebidoEm não pode ser no futuro.");
    }
}