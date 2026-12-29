namespace ProvaVida.Mobile.App.Pages;

/// <summary>
/// Página para exclusão de conta do usuário.
/// Exibe confirmação com aviso clara e solicita senha para segurança.
/// </summary>
public partial class ExcluirContaPage : ContentPage
{
    /// <summary>Inicializa a página de exclusão de conta.</summary>
    public ExcluirContaPage(ViewModels.ExcluirContaViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
