using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Gatilho do aviso de retorno (RF-705) a partir do check-in/sync que
/// chega ao servidor: dispara em segundo plano, com escopo próprio,
/// fora do caminho crítico — nunca bloqueia nem falha o check-in. Se o
/// envio imediato falhar, o ciclo do worker cobre a pendência.
/// </summary>
public sealed class RetornoEmergenciaTrigger
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RetornoEmergenciaTrigger> _logger;

    /// <summary>Inicializa o gatilho com a fábrica de escopos.</summary>
    public RetornoEmergenciaTrigger(
        IServiceScopeFactory scopeFactory,
        ILogger<RetornoEmergenciaTrigger> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Agenda a verificação de retorno pendente do usuário. Retorna na
    /// hora; o trabalho roda em segundo plano.
    /// </summary>
    public void Disparar(Guid usuarioId, DateOnly dataRetorno)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var servico = scope.ServiceProvider
                    .GetRequiredService<IEpisodiosEmergenciaService>();
                await servico.ProcessarRetornoAsync(usuarioId, dataRetorno);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Falha no gatilho de retorno do usuário {UsuarioId}; worker cobre depois.",
                    usuarioId);
            }
        });
    }
}
