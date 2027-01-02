using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Shared.Common;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Implementação de <see cref="ILogoffService"/>.
/// </summary>
/// <remarks>
/// Encerra a sessão de forma silenciosa, sem chamada à API.
/// A limpeza local é garantida mesmo se houver erro.
/// </remarks>
public class LogoffService : ILogoffService
{
    private readonly ISessionManager _sessionManager;
    private readonly ILembreteCheckinService _lembretes;
    private readonly ILogger<LogoffService> _logger;

    public LogoffService(
        ISessionManager sessionManager,
        ILembreteCheckinService lembretes,
        ILogger<LogoffService> logger)
    {
        _sessionManager = sessionManager;
        _lembretes = lembretes;
        _logger = logger;
    }

    public async Task<Result> ExecuteAsync()
    {
        try
        {
            // Best-effort: limpa a sessão localmente
            await _sessionManager.ClearSessionAsync();

            // Fase 6 (RF-605.1): logoff cancela todos os lembretes, mantendo
            // o estado para o próximo login do mesmo usuário.
            await _lembretes.CancelarAsync(apagarEstado: false);
            _logger.LogInformation("Usuário desconectado (logoff).");
            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao desconectar usuário (logoff).");
            // Mesmo com erro, retorna Ok — melhor esforço para limpar dados locais
            return Result.Ok();
        }
    }
}
