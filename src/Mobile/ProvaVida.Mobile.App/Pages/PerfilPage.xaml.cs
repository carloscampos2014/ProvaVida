using ProvaVida.Mobile.App.ViewModels;

namespace ProvaVida.Mobile.App.Pages;

public partial class PerfilPage : ContentPage
{
    private readonly PerfilViewModel _vm;

    public PerfilPage(PerfilViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.CarregarDadosAsync();
    }

    private void OnHamburgerTapped(object? sender, TappedEventArgs e)
    {
        Shell.Current.FlyoutIsPresented = true;
    }

    private async void OnAlterarPerfilClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("alterar-perfil");
    }

    private async void OnExcluirContaClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("excluir-conta");
    }
}
