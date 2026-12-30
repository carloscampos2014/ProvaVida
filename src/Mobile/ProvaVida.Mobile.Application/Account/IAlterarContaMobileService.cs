using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Contrato para alteração de dados da conta no app mobile.
/// </summary>
/// <remarks>
/// Coordena validação, hashing, chamada à API e atualização local do SQLite.
/// </remarks>
public interface IAlterarContaMobileService
{
    /// <summary>
    /// Altera os dados da conta do usuário autenticado.
    /// </summary>
    /// <param name="novoNome">Novo nome do usuário (1–100 caracteres).</param>
    /// <param name="novoWhatsapp">Novo WhatsApp (10–11 dígitos).</param>
    /// <param name="contatoEmergenciaNome">Nome do contato de emergência.</param>
    /// <param name="contatoEmergenciaEmail">E-mail do contato de emergência.</param>
    /// <param name="contatoEmergenciaWhatsapp">WhatsApp do contato de emergência (10–11 dígitos).</param>
    /// <param name="senhaAnterior">Senha anterior em texto puro para confirmação.</param>
    /// <param name="senhaNova">Senha nova em texto puro (opcional). Se fornecida, atualiza a senha.</param>
    /// <returns>
    /// <see cref="Result"/> de sucesso se alteração aceita e dados locais atualizados;
    /// falha com mensagem explicativa se dados inválidos, senha anterior incorreta ou erro de rede.
    /// </returns>
    Task<Result> ExecuteAsync(
        string novoNome,
        string novoWhatsapp,
        string contatoEmergenciaNome,
        string contatoEmergenciaEmail,
        string contatoEmergenciaWhatsapp,
        string senhaAnterior,
        string? senhaNova = null);
}
