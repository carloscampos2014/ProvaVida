namespace ProvaVida.Api.Application.Commands;

/// <summary>
/// Comando para excluir a conta do usuário autenticado.
/// </summary>
/// <remarks>
/// Senha anterior obrigatória como confirmação. A operação é irreversível:
/// remove o usuário e todos os dados associados (check-ins, tokens, notificações).
/// </remarks>
public record ExcluirContaCommand(string SenhaHashAnterior)
{
    /// <summary>
    /// Factory para criar comando a partir de DTO de request.
    /// </summary>
    public static ExcluirContaCommand FromRequest(string senhaHashAnterior) =>
        new(senhaHashAnterior);
}
