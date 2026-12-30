using ProvaVida.Shared.Common;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Contrato para exclusão de conta no app mobile.
/// </summary>
/// <remarks>
/// Coordena validação, hashing, chamada à API e limpeza local do SQLite.
/// A operação é irreversível.
/// </remarks>
public interface IExcluirContaMobileService
{
    /// <summary>
    /// Exclui a conta do usuário autenticado de forma irreversível.
    /// </summary>
    /// <param name="senhaAnterior">Senha anterior em texto puro para confirmação.</param>
    /// <returns>
    /// <see cref="Result"/> de sucesso se exclusão aceita e dados locais limpos;
    /// falha com mensagem explicativa se senha anterior incorreta ou erro de rede.
    /// </returns>
    Task<Result> ExecuteAsync(string senhaAnterior);
}
