namespace ProvaVida.Shared.Dtos;

/// <summary>
/// Dados para exclusão irreversível da conta do usuário autenticado.
/// </summary>
/// <remarks>
/// <see cref="SenhaHashAnterior"/> é obrigatório como confirmação de identidade.
/// A operação remove o usuário e todos os dados associados (check-ins, tokens, notificações).
/// </remarks>
public record ExcluirContaRequest(
    string SenhaHashAnterior
);
