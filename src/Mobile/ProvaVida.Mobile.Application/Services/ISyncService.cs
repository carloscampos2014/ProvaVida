using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;

namespace ProvaVida.Mobile.Application.Services;

/// <summary>
/// Serviço de sincronismo de check-ins entre SQLite local e API ProvaVida.
/// Implementa estratégia offline-first com pull (do servidor) e push (para o servidor).
/// </summary>
/// <remarks>
/// <para>
/// Pull: busca check-ins pendentes do servidor baseado no offset de última sincronização.
/// Push: envia check-ins pendentes (Sincronizado=false) ao servidor.
/// </para>
/// <para>
/// Tratamento de 404: quando API indica conta deletada, limpa SQLite e redireciona Login.
/// </para>
/// </remarks>
public interface ISyncService
{
    /// <summary>Pull: busca check-ins pendentes do servidor.</summary>
    /// <returns>
    /// <see cref="Result{T}"/> com coleção de check-ins recebidos (pode ser vazia);
    /// <c>Fail</c> com <c>MessageErro="404"</c> se conta deletada no servidor.
    /// </returns>
    Task<Result<IEnumerable<Checkin>>> PullAsync();

    /// <summary>Push: envia check-ins pendentes ao servidor.</summary>
    /// <returns>
    /// <see cref="Result"/> com <c>Success=true</c> se todos sincronizados;
    /// <c>Fail</c> com <c>MessageErro="404"</c> se conta deletada no servidor.
    /// </returns>
    Task<Result> PushAsync();
}
