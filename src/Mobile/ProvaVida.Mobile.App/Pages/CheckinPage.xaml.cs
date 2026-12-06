using ProvaVida.Mobile.App.ViewModels;

namespace ProvaVida.Mobile.App.Pages;

/// <summary>
/// Tela principal de check-in diário do app Prova de Vida.
/// Layout e estilo consistentes com a versão de referência em origin/backup-original.
/// </summary>
public partial class CheckinPage : ContentPage
{
    private readonly CheckinViewModel _viewModel;

    /// <summary>Inicializa a página com o ViewModel injetado.</summary>
    /// <param name="viewModel">ViewModel com lógica de check-in e estado da UI.</param>
    public CheckinPage(CheckinViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <summary>
    /// Carrega o estado do check-in sempre que a tela se torna visível.
    /// </summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.CarregarEstadoAsync();
    }

    private void OnHamburgerTapped(object? sender, TappedEventArgs e)
    {
        Shell.Current.FlyoutIsPresented = true;
    }

    private async void OnPerfilTapped(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync("//PerfilPage");
    }
}
