using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Account;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Navigation;

namespace ProvaVida.Mobile.App.ViewModels;

public partial class AlterarPerfilViewModel : ObservableObject
{
    private readonly IAlterarContaMobileService _alterarContaService;
    private readonly ISessionManager _sessionManager;
    private readonly IAppNavigation _navigation;
    private readonly ILogger<AlterarPerfilViewModel> _logger;

    [ObservableProperty]
    public partial string NovoNome { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NovoWhatsapp { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoEmergenciaNome { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoEmergenciaEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ContatoEmergenciaWhatsapp { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SenhaAnterior { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? SenhaNova { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string Mensagem { get; set; } = string.Empty;

    public AlterarPerfilViewModel(
        IAlterarContaMobileService alterarContaService,
        ISessionManager sessionManager,
        IAppNavigation navigation,
        ILogger<AlterarPerfilViewModel> logger)
    {
        _alterarContaService = alterarContaService;
        _sessionManager = sessionManager;
        _navigation = navigation;
        _logger = logger;
    }

    [RelayCommand]
    public async Task CarregarDadosAsync()
    {
        try
        {
            var usuario = await _sessionManager.GetCurrentUserAsync();
            if (usuario is not null)
            {
                NovoNome = usuario.Nome;
                NovoWhatsapp = usuario.Whatsapp;
                ContatoEmergenciaNome = usuario.ContatoEmergenciaNome;
                ContatoEmergenciaEmail = usuario.ContatoEmergenciaEmail;
                ContatoEmergenciaWhatsapp = usuario.ContatoEmergenciaWhatsapp;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao carregar dados do perfil.");
        }
    }

    [RelayCommand]
    public async Task SalvarAlteracoesAsync()
    {
        try
        {
            IsLoading = true;
            Mensagem = string.Empty;

            var resultado = await _alterarContaService.ExecuteAsync(
                NovoNome, NovoWhatsapp,
                ContatoEmergenciaNome, ContatoEmergenciaEmail, ContatoEmergenciaWhatsapp,
                SenhaAnterior, SenhaNova);

            if (resultado.Success)
            {
                Mensagem = "Perfil atualizado com sucesso!";
                await Task.Delay(1500);
                await _navigation.GoBackAsync();
            }
            else
            {
                Mensagem = resultado.MessageErro ?? "Erro ao atualizar perfil.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao salvar alterações do perfil.");
            Mensagem = "Erro ao processar alteração.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task CancelarAsync()
    {
        await _navigation.GoBackAsync();
    }
}
