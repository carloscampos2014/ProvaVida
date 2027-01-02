using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using ProvaVida.Mobile.App.Lembretes;

namespace ProvaVida.Mobile.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Toque na notificação de lembrete com o app fechado: quem navega é
        // o fluxo de inicialização (logado → Check-in; senão → Login), então
        // aqui o extra só é consumido para não vazar para um OnNewIntent.
        Intent?.RemoveExtra(LembretesAndroid.ExtraRota);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;

        // Toque na notificação com o app já aberto (RF-602.4): ir para a
        // tela de check-in. Se o Shell ainda não existe, o fluxo de
        // inicialização resolve na abertura.
        if (intent?.GetStringExtra(LembretesAndroid.ExtraRota) != LembretesAndroid.RotaCheckin)
            return;

        intent.RemoveExtra(LembretesAndroid.ExtraRota);

        if (Shell.Current is null)
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await Shell.Current.GoToAsync("//CheckinPage");
            }
            catch (Exception)
            {
                // Navegação é best-effort aqui: o usuário já está no app.
            }
        });
    }
}
