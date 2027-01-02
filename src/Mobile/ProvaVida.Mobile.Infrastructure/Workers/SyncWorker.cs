using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Services;

namespace ProvaVida.Mobile.Infrastructure.Workers;

/// <summary>
/// Worker de sincronismo — executa pull+push de check-ins a cada 1 hora.
/// </summary>
/// <remarks>
/// <para>
/// Estratégia offline-first: pull primeiro (fonte da verdade é o servidor), depois push (RF-401).
/// Se pull retornar 404 (conta deletada), o worker para automaticamente (RF-403.4).
/// Respeita conectividade: só executa quando <see cref="IConnectivityService.IsInternetAvailable"/> (RF-401.8).
/// </para>
/// <para>
/// O worker usa <see cref="IServiceScope"/> para resolver serviços scoped em cada ciclo,
/// pois <see cref="BackgroundService"/> é singleton no .NET generic host.
/// </para>
/// </remarks>
public class SyncWorker : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SyncWorker> _logger;

    /// <summary>
    /// Inicializa o worker de sincronismo.
    /// </summary>
    public SyncWorker(IServiceProvider serviceProvider, ILogger<SyncWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SyncWorker iniciado. Intervalo: {Intervalo}h.", Intervalo.TotalHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Intervalo, stoppingToken);

            if (stoppingToken.IsCancellationRequested)
                break;

            using var scope = _serviceProvider.CreateScope();
            var connectivityService = scope.ServiceProvider.GetRequiredService<IConnectivityService>();

            if (!connectivityService.IsInternetAvailable)
            {
                _logger.LogInformation("SyncWorker: sem internet. Aguardando próximo ciclo.");
                continue;
            }

            var syncService = scope.ServiceProvider.GetRequiredService<ISyncService>();

            // Pull primeiro — servidor é fonte da verdade (RF-401)
            var pullResult = await syncService.PullAsync();
            if (!pullResult.Success)
            {
                if (pullResult.MessageErro == "404")
                {
                    _logger.LogWarning("SyncWorker: conta deletada no servidor. Encerrando worker.");
                    break; // RF-403.4: parar o worker
                }

                _logger.LogWarning("SyncWorker: falha no pull — {Erro}. Pulando push neste ciclo.", pullResult.MessageErro);
                continue;
            }

            // Push apenas se pull foi bem-sucedido
            var pushResult = await syncService.PushAsync();
            if (!pushResult.Success)
            {
                if (pushResult.MessageErro == "404")
                {
                    _logger.LogWarning("SyncWorker: conta deletada no servidor durante push. Encerrando worker.");
                    break;
                }

                _logger.LogWarning("SyncWorker: falha no push — {Erro}.", pushResult.MessageErro);
            }
            else
            {
                _logger.LogInformation("SyncWorker: ciclo de sincronismo concluído com sucesso.");
            }
        }

        _logger.LogInformation("SyncWorker encerrado.");
    }
}
