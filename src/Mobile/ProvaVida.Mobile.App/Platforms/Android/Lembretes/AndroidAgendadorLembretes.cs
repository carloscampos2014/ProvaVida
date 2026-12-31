using Android.App;
using Android.Content;
using Android.OS;
using ProvaVida.Mobile.Application.Lembretes;

namespace ProvaVida.Mobile.App.Lembretes;

/// <summary>
/// Implementação Android de <see cref="IAgendadorLembretes"/> com
/// <c>AlarmManager</c> (Fase 6, task 6.2), código de plataforma próprio,
/// sem pacote novo. Cada tipo tem request code fixo, então reagendar
/// substitui o alarme anterior e tipo ausente da lista é cancelado
/// (semântica de substituir o conjunto, RF-607.1).
/// </summary>
/// <remarks>
/// Exato se o sistema permitir (<c>CanScheduleExactAlarms</c>, Android 12+),
/// senão inexato com <c>SetAndAllowWhileIdle</c>. Não pede
/// <c>SCHEDULE_EXACT_ALARM</c> nesta fase — decisão do design: lembrete das
/// 20h não precisa de precisão de segundo e cada tela de permissão é atrito.
/// </remarks>
public class AndroidAgendadorLembretes : IAgendadorLembretes
{
    /// <inheritdoc/>
    public Task AgendarAsync(IReadOnlyList<LembreteAgendado> lembretes)
    {
        var context = Android.App.Application.Context;
        LembretesAndroid.GarantirCanal(context);

        foreach (var tipo in Enum.GetValues<TipoLembrete>())
        {
            var lembrete = lembretes.FirstOrDefault(l => l.Tipo == tipo);
            if (lembrete is null)
                Cancelar(context, tipo);
            else
                Agendar(context, lembrete);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task CancelarTodosAsync()
    {
        var context = Android.App.Application.Context;
        foreach (var tipo in Enum.GetValues<TipoLembrete>())
            Cancelar(context, tipo);

        return Task.CompletedTask;
    }

    private static void Agendar(Context context, LembreteAgendado lembrete)
    {
        var alarmManager = AlarmManagerDe(context);
        if (alarmManager is null)
            return;

        var pendingIntent = PendingIntentDoAlarme(context, lembrete.Tipo);
        if (pendingIntent is null)
            return;

        var disparoMillis = ParaEpochMillis(lembrete.InstanteLocal);

        if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
        {
            if (PodeAlarmeExato(alarmManager))
            {
                try
                {
                    alarmManager.SetExactAndAllowWhileIdle(
                        AlarmType.RtcWakeup, disparoMillis, pendingIntent);
                    return;
                }
                catch (Java.Lang.SecurityException)
                {
                    // Permissão de alarme exato revogada entre a checagem e o
                    // agendamento: cai para o inexato em vez de falhar.
                }
            }

            alarmManager.SetAndAllowWhileIdle(
                AlarmType.RtcWakeup, disparoMillis, pendingIntent);
        }
        else
        {
            alarmManager.Set(AlarmType.RtcWakeup, disparoMillis, pendingIntent);
        }
    }

    private static void Cancelar(Context context, TipoLembrete tipo)
    {
        var pendingIntent = PendingIntentDoAlarme(context, tipo);
        if (pendingIntent is null)
            return;

        AlarmManagerDe(context)?.Cancel(pendingIntent);
        pendingIntent.Cancel();
    }

    private static AlarmManager? AlarmManagerDe(Context context) =>
        context.GetSystemService(Context.AlarmService) as AlarmManager;

    private static bool PodeAlarmeExato(AlarmManager alarmManager)
    {
        // Antes do Android 12 não há permissão de alarme exato: pode.
        if (Build.VERSION.SdkInt < BuildVersionCodes.S)
            return true;

        return alarmManager.CanScheduleExactAlarms;
    }

    private static PendingIntent? PendingIntentDoAlarme(Context context, TipoLembrete tipo)
    {
        var intent = new Intent(context, typeof(LembreteReceiver));
        intent.SetAction($"{context.PackageName}.LEMBRETE.{tipo}");
        intent.PutExtra(LembretesAndroid.ExtraTipo, (int)tipo);

        return PendingIntent.GetBroadcast(
            context,
            LembretesAndroid.RequestCode(tipo),
            intent,
            LembretesAndroid.FlagsPendingIntent());
    }

    private static long ParaEpochMillis(DateTime instanteLocal)
    {
        // InstanteLocal é hora de parede do aparelho, sem Kind confiável:
        // fixa o offset local daquele instante antes de converter.
        var offset = TimeZoneInfo.Local.GetUtcOffset(instanteLocal);
        return new DateTimeOffset(
            DateTime.SpecifyKind(instanteLocal, DateTimeKind.Unspecified), offset)
            .ToUnixTimeMilliseconds();
    }
}
