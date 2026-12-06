namespace ProvaVida.Api.Application.Commands;

/// <summary>
/// Comando para alterar dados da conta do usuário autenticado.
/// </summary>
/// <remarks>
/// Senha anterior obrigatória como confirmação. Se novo nome ou WhatsApp forem
/// fornecidos, eles substituem os valores atuais. Se novo hash de senha for fornecido,
/// atualiza a senha no servidor e revoga todos os refresh tokens deste usuário.
/// </remarks>
public record AlterarContaCommand(
    string Nome,
    string Whatsapp,
    string SenhaHashAnterior,
    string? SenhaHashNova = null
)
{
    /// <summary>
    /// Factory para criar comando a partir de DTO de request.
    /// </summary>
    public static AlterarContaCommand FromRequest(
        string nome,
        string whatsapp,
        string senhaHashAnterior,
        string? senhaHashNova = null) =>
        new(nome, whatsapp, senhaHashAnterior, senhaHashNova);
}
