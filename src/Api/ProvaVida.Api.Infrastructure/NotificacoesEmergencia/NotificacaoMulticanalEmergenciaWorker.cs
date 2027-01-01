using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Worker de episódios de emergência (Fase 7, task 7.5) — primeiro
/// worker da API. <see cref="BackgroundService"/> próprio, sem Hangfire
/// (justificativa no design: dependência nova + dashboard numa VM de
/// 951 MB para agendar três eventos). Acorda para a detecção diária
/// 20h50 America/Sao_Paulo, janela de graça expirada ou retry de
/// ligação vencido, com teto de 1h por dormida; ao subir roda um ciclo
/// completo de recuperação (RF-701.6) — a idempotência no banco torna
/// o ciclo extra inofensivo. Uma instância só na VM; a proteção contra
/// duplicidade é a unicidade no banco.
/// </summary>
public sealed class NotificacaoMulticanalEmergenciaWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _relogio;
    private readonly ILogger<NotificacaoMulticanalEmergenciaWorker> _logger;

    /// <summary>Inicializa o worker com escopo por ciclo e relógio injetado.</summary>
    public NotificacaoMulticanalEmergenciaWorker(
        IServiceScopeFactory scopeFactory,
        TimeProvider relogio,
        ILogger<NotificacaoMulticanalEmergenciaWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _relogio = relogio;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Worker de episódios de emergência iniciado; ciclo de recuperação ao subir.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var proximoEvento = await ExecutarCicloComEscopoAsync(stoppingToken);

            var agora = _relogio.GetUtcNow();
            var dormida = proximoEvento - agora;
            if (dormida < TimeSpan.FromSeconds(30))
                dormida = TimeSpan.FromSeconds(30);
            if (dormida > AgendamentoEmergencia.DormidaMaxima)
                dormida = AgendamentoEmergencia.DormidaMaxima;

            try
            {
                await Task.Delay(dormida, _relogio, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task<DateTimeOffset> ExecutarCicloComEscopoAsync(
        CancellationToken stoppingToken)
    {
        try
        {
            // Escopo por ciclo: worker é singleton, repositórios e o
            // serviço de episódios são scoped.
            using var scope = _scopeFactory.CreateScope();
            var servico = scope.ServiceProvider
                .GetRequiredService<IEpisodiosEmergenciaService>();

            await servico.ExecutarCicloAsync(stoppingToken);
            return await servico.CalcularProximoEventoAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Falha do ciclo inteiro não mata o worker: registra e o
            // próximo evento continua agendado (teto de 1h).
            _logger.LogError(ex, "Falha no ciclo do worker de episódios de emergência.");
            return _relogio.GetUtcNow() + AgendamentoEmergencia.DormidaMaxima;
        }
    }
}
