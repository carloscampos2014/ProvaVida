using FluentValidation;
using ProvaVida.Api.Application.Commands;

namespace ProvaVida.Api.Application.Validators;

/// <summary>
/// Validador FluentValidation para o comando de exclusão de conta.
/// </summary>
/// <remarks>
/// Valida: hash anterior (64 caracteres SHA-256) obrigatório como confirmação de identidade.
/// </remarks>
public class ExcluirContaValidator : AbstractValidator<ExcluirContaCommand>
{
    /// <summary>Inicializa as regras de validação.</summary>
    public ExcluirContaValidator()
    {
        RuleFor(x => x.SenhaHashAnterior)
            .NotEmpty().WithMessage("Senha é obrigatória para confirmar a exclusão da conta.")
            .Length(64).WithMessage("Senha deve ter exatamente 64 caracteres (SHA-256 hex).");
    }
}
