using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.App.Services;

namespace ProvaVida.Mobile.App.Lembretes;

/// <summary>
/// Peças Android compartilhadas dos lembretes locais (Fase 6, task 6.2):
/// canal de notificação, exibição, request codes fixos e reagendamento a
/// partir do estado salvo. Usado pelo agendador e pelos receivers, que rodam
/// sem o contêiner DI do MAUI necessariamente vivo.
/// </summary>
internal static class LembretesAndroid
{
    /// <summary>Canal de notificação dos lembretes (design da Fase 6).</summary>
    public const string CanalId = "lembretes_checkin";

    /// <summary>Extra do intent do alarme: tipo do lembrete (valor do enum).</summary>
    public const string ExtraTipo = "lembrete_tipo";

    /// <summary>Extra do intent de abertura: rota pedida pelo toque na notificação.</summary>
    public const string ExtraRota = "rota";

    /// <summary>Rota de check-in pedida pelo toque na notificação (RF-602.4).</summary>
    public const string RotaCheckin = "checkin";

    // Request codes fixos por tipo: reagendar substitui o alarme anterior
    // em vez de duplicar (RF-607.1). Os de abertura são outros para não
    // colidir com os PendingIntents de broadcast dos alarmes.
    private const int RequestCodeDiario = 6001;
    private const int RequestCodeSegundoDia = 6002;
    private const int RequestCodeAbrirDiario = 6011;
    private const int RequestCodeAbrirSegundoDia = 6012;

    private const string TagLog = "ProvaVidaLembretes";

    /// <summary>Request code fixo do alarme de cada tipo.</summary>
    public static int RequestCode(TipoLembrete tipo) =>
        tipo == TipoLembrete.SegundoDia ? RequestCodeSegundoDia : RequestCodeDiario;

    /// <summary>
    /// Cria o canal de notificação se ainda não existir (Android 8+; antes
    /// disso canal não existe e a prioridade vai no builder).
    /// </summary>
    public static void GarantirCanal(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var manager = NotificationManager.FromContext(context);
        if (manager is null || manager.GetNotificationChannel(CanalId) is not null)
            return;

        var canal = new NotificationChannel(
            CanalId, "Lembretes de check-in", NotificationImportance.High)
        {
            Description = "Avisos quando você está sem fazer o check-in do dia."
        };
        canal.LockscreenVisibility = NotificationVisibility.Public;
        manager.CreateNotificationChannel(canal);
    }

    /// <summary>
    /// Exibe a notificação do tipo, com título/textos aprovados das
    /// constantes. Sem permissão (Android 13+) ou com notificações
    /// desligadas, simplesmente não exibe — o alarme continua agendado e
    /// volta a aparecer se a permissão for concedida depois (RF-606.3).
    /// </summary>
    public static void ExibirNotificacao(Context context, TipoLembrete tipo)
    {
        try
        {
            if (!TemPermissaoNotificacao(context))
                return;

            var manager = NotificationManager.FromContext(context);
            if (manager is null)
                return;

            if (Build.VERSION.SdkInt >= BuildVersionCodes.N && !manager.AreNotificationsEnabled())
                return;

            GarantirCanal(context);

            var texto = tipo == TipoLembrete.SegundoDia
                ? LembretesCheckinConstantes.TextoLembreteSegundoDia
                : LembretesCheckinConstantes.TextoLembreteDiario;

            var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
                ? new Notification.Builder(context, CanalId)
#pragma warning disable CS0618 // Builder sem canal é o caminho pré-Android 8.
                : new Notification.Builder(context);
#pragma warning restore CS0618

            builder
                .SetSmallIcon(IconePequeno(context))
                .SetContentTitle(LembretesCheckinConstantes.Titulo)
                .SetContentText(texto)
                .SetStyle(new Notification.BigTextStyle().BigText(texto))
                .SetAutoCancel(true)
                .SetVisibility(NotificationVisibility.Public)
                .SetContentIntent(PendingIntentAbrirApp(context, tipo));

            if (Build.VERSION.SdkInt < BuildVersionCodes.O)
                builder.SetPriority((int)NotificationPriority.High);

            var notificacao = builder.Build();
            manager.Notify(RequestCode(tipo), notificacao);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TagLog, $"Erro ao exibir lembrete {tipo}: {ex.Message}");
        }
    }

    /// <summary>
    /// Reagenda os próximos lembretes a partir do estado salvo em
    /// Preferences, sem abrir o app e sem DI/SQLite (RF-601.4, RF-602.3).
    /// Estado ausente ou sem usuário: não agenda nada — a próxima abertura
    /// do app recalcula do banco.
    /// </summary>
    public static void ReagendarDoEstadoSalvo()
    {
        try
        {
            var estado = new MauiEstadoLembretesStore().Ler();
            if (estado.UsuarioId is null)
                return;

            var alarmes = CalculadoraLembretesCheckin.CalcularProximosAlarmes(
                estado.UltimoCheckin, estado.PrimeiroLogin, DateTime.Now);

            // A implementação Android é síncrona por baixo; o Task já vem concluído.
            new AndroidAgendadorLembretes().AgendarAsync(alarmes).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TagLog, $"Erro ao reagendar lembretes do estado salvo: {ex.Message}");
        }
    }

    /// <summary>Registra erro de receiver sem derrubar o processo do app.</summary>
    public static void RegistrarErro(string mensagem, Exception ex) =>
        Android.Util.Log.Error(TagLog, $"{mensagem}: {ex.Message}");

    private static bool TemPermissaoNotificacao(Context context)
    {
        // POST_NOTIFICATIONS só existe como permissão runtime no Android 13+.
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu)
            return true;

        return context.CheckSelfPermission("android.permission.POST_NOTIFICATIONS")
            == Permission.Granted;
    }

    private static int IconePequeno(Context context)
    {
        // Sem drawable monocromático dedicado nesta fase: reaproveita o
        // ícone do app gerado pelo MAUI (declarado no design).
        var icone = context.Resources?.GetIdentifier(
            "appicon", "mipmap", context.PackageName) ?? 0;
        return icone != 0 ? icone : Android.Resource.Drawable.IcDialogInfo;
    }

    private static PendingIntent? PendingIntentAbrirApp(Context context, TipoLembrete tipo)
    {
        var intent = new Intent(context, typeof(MainActivity));
        intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        intent.PutExtra(ExtraRota, RotaCheckin);

        var requestCode = tipo == TipoLembrete.SegundoDia
            ? RequestCodeAbrirSegundoDia
            : RequestCodeAbrirDiario;

        return PendingIntent.GetActivity(context, requestCode, intent, FlagsPendingIntent());
    }

    /// <summary>Flags dos PendingIntents: substituir o anterior e imutável onde existe.</summary>
    internal static PendingIntentFlags FlagsPendingIntent()
    {
        var flags = PendingIntentFlags.UpdateCurrent;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            flags |= PendingIntentFlags.Immutable;
        return flags;
    }
}
