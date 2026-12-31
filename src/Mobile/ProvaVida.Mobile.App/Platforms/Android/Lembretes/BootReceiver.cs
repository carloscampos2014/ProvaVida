using Android.App;
using Android.Content;

namespace ProvaVida.Mobile.App.Lembretes;

/// <summary>
/// Reagenda os lembretes depois de reiniciar o aparelho ou atualizar o app
/// (Fase 6, task 6.2): alarmes do <c>AlarmManager</c> não sobrevivem a
/// nenhum dos dois (RF-601.4). Lê só o estado salvo em Preferences, sem
/// abrir o app. Exportado porque quem envia é o sistema; são broadcasts
/// protegidos, que só o Android pode disparar.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced })]
public class BootReceiver : BroadcastReceiver
{
    /// <inheritdoc/>
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        try
        {
            LembretesAndroid.ReagendarDoEstadoSalvo();
        }
        catch (Exception ex)
        {
            LembretesAndroid.RegistrarErro("Erro no receiver de boot dos lembretes", ex);
        }
    }
}
