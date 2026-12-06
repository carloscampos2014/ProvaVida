using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Services;

namespace ProvaVida.Mobile.Infrastructure.Workers;

/// <summary>
/// Worker de heartbeat — envia sinal de vida ao servidor a cada 3 horas.
/// </summary>
/// <remarks>
/// <para>
/// Respeita conectividade: só envia se <see cref="IConnectivityService.IsInternetAvailable"/> (RF-402.6).
/// Se a API retornar 404 (conta deletada), encerra o worker automaticamente (RF-403.4).
/// </para>
/// </remarks>
public class HeartbeatWorker : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(3);

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<HeartbeatWorker> _logger;

    /// <summary>
    /// Inicializa o worker de heartbeat.
    /// </summary>
    public HeartbeatWorker(IServiceProvider serviceProvider, ILogger<HeartbeatWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("HeartbeatWorker iniciado. Intervalo: {Intervalo}h.", Intervalo.TotalHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Intervalo, stoppingToken);

            if (stoppingToken.IsCancellationRequested)
                break;

            using var scope = _serviceProvider.CreateScope();
            var connectivityService = scope.ServiceProvider.GetRequiredService<IConnectivityService>();

            if (!connectivityService.IsInternetAvailable)
            {
                _logger.LogInformation("HeartbeatWorker: sem conexão com a internet. Tentará no próximo ciclo.");
                continue;
            }

            var heartbeatService = scope.ServiceProvider.GetRequiredService<IHeartbeatMobileService>();
            var result = await heartbeatService.EnviarAsync();

            if (!result.Success)
            {
                if (result.MessageErro == "404")
                {
                    _logger.LogWarning("HeartbeatWorker: conta deletada (404). Encerrando worker.");
                    break;
                }

                _logger.LogWarning("HeartbeatWorker: falha ao enviar heartbeat: {Erro}", result.MessageErro);
            }
            else
            {
                _logger.LogInformation("HeartbeatWorker: heartbeat enviado com sucesso.");
            }
        }

        _logger.LogInformation("HeartbeatWorker encerrado.");
    }
}
