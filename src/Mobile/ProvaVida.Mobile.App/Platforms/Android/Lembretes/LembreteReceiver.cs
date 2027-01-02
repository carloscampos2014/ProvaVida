using Android.App;
using Android.Content;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.App.Services;

namespace ProvaVida.Mobile.App.Lembretes;

/// <summary>
/// Receiver do disparo dos alarmes de lembrete (Fase 6, task 6.2).
/// Exibe a notificação do tipo — se o estado salvo ainda justificar — e
/// reagenda o próximo a partir do mesmo estado, sem depender de o usuário
/// abrir o app (RF-602.3). Declarado via atributo; o .NET Android gera a
/// entrada no manifest a partir dele.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public class LembreteReceiver : BroadcastReceiver
{
    /// <inheritdoc/>
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        try
        {
            var tipo = (TipoLembrete)(intent?.GetIntExtra(
                LembretesAndroid.ExtraTipo, (int)TipoLembrete.Diario)
                ?? (int)TipoLembrete.Diario);

            var estado = new MauiEstadoLembretesStore().Ler();

            // Sem usuário logado neste aparelho: nada a exibir nem reagendar.
            if (estado.UsuarioId is null)
                return;

            var hoje = DateOnly.FromDateTime(DateTime.Now);
            if (CalculadoraLembretesCheckin.DeveExibir(
                    tipo, estado.UltimoCheckin, estado.PrimeiroLogin, hoje))
            {
                LembretesAndroid.ExibirNotificacao(context, tipo);
            }

            LembretesAndroid.ReagendarDoEstadoSalvo();
        }
        catch (Exception ex)
        {
            LembretesAndroid.RegistrarErro("Erro no receiver de lembrete", ex);
        }
    }
}
