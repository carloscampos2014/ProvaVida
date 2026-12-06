using ProvaVida.Shared.Common;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Contrato para logoff (saída) do usuário no app mobile.
/// </summary>
/// <remarks>
/// Encerra a sessão localmente sem chamada à API (best-effort).
/// O token expirará naturalmente no servidor em 60 minutos.
/// </remarks>
public interface ILogoffService
{
    /// <summary>
    /// Encerra a sessão do usuário: limpa dados locais do SQLite e tokens do SecureStorage.
    /// </summary>
    /// <returns>
    /// <see cref="Result"/> de sucesso após limpeza local, mesmo que alguma operação falhe
    /// (melhor esforço — a limpeza local é a prioridade).
    /// </returns>
    Task<Result> ExecuteAsync();
}
