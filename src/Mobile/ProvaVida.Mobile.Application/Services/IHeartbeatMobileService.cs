using ProvaVida.Shared.Common;

namespace ProvaVida.Mobile.Application.Services;

/// <summary>
/// Serviço mobile de heartbeat — envia sinal de vida ao servidor a cada execução.
/// </summary>
/// <remarks>
/// Se o servidor retornar 404 (conta deletada), limpa o SQLite e redireciona para Login (RF-403.1).
/// Se não houver internet, retorna <see cref="Result.Fail"/> sem lançar exceção (RF-402.6).
/// </remarks>
public interface IHeartbeatMobileService
{
    /// <summary>
    /// Envia heartbeat ao servidor. Salva localmente no SQLite em caso de sucesso.
    /// </summary>
    /// <returns>
    /// <see cref="Result.Ok"/> se enviado com sucesso;
    /// <see cref="Result.Fail"/> com <c>MessageErro="404"</c> se conta deletada;
    /// <see cref="Result.Fail"/> com mensagem descritiva para outros erros.
    /// </returns>
    Task<Result> EnviarAsync();
}
