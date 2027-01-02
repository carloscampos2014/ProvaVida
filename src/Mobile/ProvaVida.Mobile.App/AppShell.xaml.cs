using ProvaVida.Mobile.Application.Auth;

namespace ProvaVida.Mobile.App;

public partial class AppShell : Shell
{
    private readonly ISessionManager _sessionManager;

    public AppShell(ISessionManager sessionManager)
    {
        InitializeComponent();
        _sessionManager = sessionManager;

        // Rotas globais: empilham sobre o Perfil e permitem voltar com ".."
        Routing.RegisterRoute("alterar-perfil", typeof(Pages.AlterarPerfilPage));
        Routing.RegisterRoute("excluir-conta", typeof(Pages.ExcluirContaPage));
    }

    public async Task AtualizarFlyoutHeaderAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null) return;

        FlyoutNome.Text = usuario.Nome;
        FlyoutEmail.Text = usuario.Email;
        FlyoutAvatar.Text = string.IsNullOrEmpty(usuario.Nome)
            ? "?"
            : usuario.Nome[0].ToString().ToUpper();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await AtualizarFlyoutHeaderAsync();
    }
}
