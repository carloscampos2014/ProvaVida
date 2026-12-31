using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Lembretes;

namespace ProvaVida.Mobile.App.Services;

/// <summary>
/// Implementação de <see cref="IPermissaoLembretesService"/> (Fase 6,
/// task 6.2): explica para que serve a permissão de notificação e pede em
/// runtime no primeiro login (Android 13+; antes disso ela não existe).
/// Negada, avisa uma única vez e não insiste (RF-606). O aviso único fica
/// na flag <c>permissao_avisada</c> do estado dos lembretes.
/// </summary>
public class MauiPermissaoLembretesService : IPermissaoLembretesService
{
    private readonly IEstadoLembretesStore _estadoStore;
    private readonly ILogger<MauiPermissaoLembretesService> _logger;

    /// <summary>Inicializa uma nova instância de <see cref="MauiPermissaoLembretesService"/>.</summary>
    public MauiPermissaoLembretesService(
        IEstadoLembretesStore estadoStore,
        ILogger<MauiPermissaoLembretesService> logger)
    {
        _estadoStore = estadoStore;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task SolicitarSeNecessarioAsync()
    {
        try
        {
#if ANDROID
            if (!OperatingSystem.IsAndroidVersionAtLeast(33))
                return;

            var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
            if (status == PermissionStatus.Granted)
                return;

            var estado = _estadoStore.Ler();
            if (estado.PermissaoAvisada)
                return;

            await Shell.Current.DisplayAlertAsync(
                "Lembretes de check-in",
                "O ProvaVida pode te lembrar às 20h se você ainda não tiver " +
                "feito o check-in do dia. Para isso, ele precisa da sua " +
                "permissão para mostrar notificações.",
                "Entendi");

            status = await Permissions.RequestAsync<Permissions.PostNotifications>();
            if (status == PermissionStatus.Granted)
                return;

            estado.PermissaoAvisada = true;
            _estadoStore.Salvar(estado);

            await Shell.Current.DisplayAlertAsync(
                "Lembretes desativados",
                "Sem a permissão de notificações, os lembretes de check-in " +
                "não vão aparecer. Você pode ativar depois nas configurações " +
                "do Android, em Apps → ProvaVida → Notificações.",
                "OK");
#else
            // Sem lembrete local fora do Android nesta fase.
            _ = _estadoStore;
            await Task.CompletedTask;
#endif
        }
        catch (Exception ex)
        {
            // Best-effort: permissão de lembrete nunca bloqueia o login.
            _logger.LogError(ex, "Erro ao pedir permissão de notificação dos lembretes.");
        }
    }
}
