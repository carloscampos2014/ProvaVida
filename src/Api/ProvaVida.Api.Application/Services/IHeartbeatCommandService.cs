using ProvaVida.Api.Application.Commands;
using ProvaVida.Shared.Common;

namespace ProvaVida.Api.Application.Services;

/// <summary>Contrato do serviço de comandos de heartbeat.</summary>
public interface IHeartbeatCommandService
{
    /// <summary>
    /// Envio de heartbeat de prova de vida do usuário.
    /// Retorna <see cref="Result.Fail"/> se o usuário não for encontrado (404).
    /// </summary>
    Task<Result> EnviarAsync(EnviarHeartbeatCommand command);
}