namespace ProvaVida.Mobile.App.Pages;

/// <summary>
/// Página para alteração de dados do perfil do usuário.
/// Permite editar nome, WhatsApp e (opcionalmente) alterar senha.
/// </summary>
public partial class AlterarPerfilPage : ContentPage
{
    /// <summary>Inicializa a página de alteração de perfil.</summary>
    public AlterarPerfilPage(ViewModels.AlterarPerfilViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    /// <summary>Carrega os dados atuais do usuário ao aparecer a página.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (BindingContext is ViewModels.AlterarPerfilViewModel vm)
        {
            await vm.CarregarDadosCommand.ExecuteAsync(null);
        }
    }
}
