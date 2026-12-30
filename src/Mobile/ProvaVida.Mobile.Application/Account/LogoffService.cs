using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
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
    private readonly ILogger<LogoffService> _logger;

    public LogoffService(ISessionManager sessionManager, ILogger<LogoffService> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    public async Task<Result> ExecuteAsync()
    {
        try
        {
            // Best-effort: limpa a sessão localmente
            await _sessionManager.ClearSessionAsync();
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
