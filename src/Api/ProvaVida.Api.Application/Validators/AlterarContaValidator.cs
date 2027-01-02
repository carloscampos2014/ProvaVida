using FluentValidation;
using ProvaVida.Api.Application.Commands;

namespace ProvaVida.Api.Application.Validators;

/// <summary>
/// Validador FluentValidation para o comando de alteração de conta.
/// </summary>
/// <remarks>
/// Valida: nome (1–100 caracteres), WhatsApp (10–11 dígitos), contato de emergência
/// (mesmas regras do cadastro), hash anterior (64 caracteres SHA-256),
/// e hash nova (se fornecida, 64 caracteres).
/// </remarks>
public class AlterarContaValidator : AbstractValidator<AlterarContaCommand>
{
    /// <summary>Inicializa as regras de validação.</summary>
    public AlterarContaValidator()
    {
        RuleFor(x => x.Nome)
            .NotEmpty().WithMessage("Nome é obrigatório.")
            .MinimumLength(1).WithMessage("Nome deve ter pelo menos 1 caractere.")
            .MaximumLength(100).WithMessage("Nome deve ter no máximo 100 caracteres.");

        RuleFor(x => x.Whatsapp)
            .NotEmpty().WithMessage("WhatsApp é obrigatório.")
            .Matches(@"^\d{10,11}$").WithMessage("WhatsApp deve conter 10 ou 11 dígitos numéricos.");

        RuleFor(x => x.ContatoEmergenciaNome)
            .NotEmpty().WithMessage("Nome do contato de emergência é obrigatório.")
            .MaximumLength(200).WithMessage("Nome do contato deve ter no máximo 200 caracteres.");

        RuleFor(x => x.ContatoEmergenciaEmail)
            .NotEmpty().WithMessage("E-mail do contato de emergência é obrigatório.")
            .EmailAddress().WithMessage("E-mail do contato de emergência inválido.")
            .MaximumLength(254).WithMessage("E-mail do contato deve ter no máximo 254 caracteres.");

        RuleFor(x => x.ContatoEmergenciaWhatsapp)
            .NotEmpty().WithMessage("WhatsApp do contato de emergência é obrigatório.")
            .Matches(@"^\d{10,11}$").WithMessage("WhatsApp do contato deve conter 10 ou 11 dígitos numéricos.");

        RuleFor(x => x.SenhaHashAnterior)
            .NotEmpty().WithMessage("Senha anterior é obrigatória para confirmar a alteração.")
            .Length(64).WithMessage("Senha anterior deve ter exatamente 64 caracteres (SHA-256 hex).");

        RuleFor(x => x.SenhaHashNova)
            .Must(x => x == null || x.Length == 64)
            .WithMessage("Se fornecida, nova senha deve ter exatamente 64 caracteres (SHA-256 hex).");
    }
}
