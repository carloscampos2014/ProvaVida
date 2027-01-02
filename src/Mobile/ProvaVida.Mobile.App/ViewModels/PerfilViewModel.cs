using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Navigation;

namespace ProvaVida.Mobile.App.ViewModels;

public partial class PerfilViewModel : ObservableObject
{
    private readonly ISessionManager _sessionManager;
    private readonly IAuthMobileService _authService;
    private readonly IAppNavigation _navigation;
    private readonly ILogger<PerfilViewModel> _logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Inicial))]
    public partial string Nome { get; set; } = string.Empty;

    public string Inicial => string.IsNullOrWhiteSpace(Nome) ? "?" : Nome[0].ToString().ToUpper();

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Whatsapp { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoNome { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoWhatsapp { get; set; } = string.Empty;

    public PerfilViewModel(
        ISessionManager sessionManager,
        IAuthMobileService authService,
        IAppNavigation navigation,
        ILogger<PerfilViewModel> logger)
    {
        _sessionManager = sessionManager;
        _authService = authService;
        _navigation = navigation;
        _logger = logger;
    }

    [RelayCommand]
    public async Task CarregarDadosAsync()
    {
        try
        {
            var usuario = await _sessionManager.GetCurrentUserAsync();
            if (usuario is null) return;

            Nome = usuario.Nome;
            Email = usuario.Email;
            Whatsapp = usuario.Whatsapp;
            ContatoNome = usuario.ContatoEmergenciaNome;
            ContatoEmail = usuario.ContatoEmergenciaEmail;
            ContatoWhatsapp = usuario.ContatoEmergenciaWhatsapp;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao carregar dados do perfil.");
        }
    }

    [RelayCommand]
    public async Task LogoutAsync()
    {
        var confirmar = await Microsoft.Maui.Controls.Application.Current!.Windows[0].Page!.DisplayAlertAsync(
            "Sair", "Deseja realmente sair da sua conta?", "Sim", "Cancelar");

        if (!confirmar) return;

        await _authService.LogoutAsync();
        await _navigation.NavigateToLoginAsync();
    }
}
