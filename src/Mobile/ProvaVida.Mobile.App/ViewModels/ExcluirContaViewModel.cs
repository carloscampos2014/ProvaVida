using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Account;
using ProvaVida.Mobile.Application.Navigation;

namespace ProvaVida.Mobile.App.ViewModels;

public partial class ExcluirContaViewModel : ObservableObject
{
    private readonly IExcluirContaMobileService _excluirContaService;
    private readonly IAppNavigation _navigation;
    private readonly ILogger<ExcluirContaViewModel> _logger;

    [ObservableProperty]
    public partial string Senha { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string Mensagem { get; set; } = string.Empty;

    public ExcluirContaViewModel(
        IExcluirContaMobileService excluirContaService,
        IAppNavigation navigation,
        ILogger<ExcluirContaViewModel> logger)
    {
        _excluirContaService = excluirContaService;
        _navigation = navigation;
        _logger = logger;
    }

    [RelayCommand]
    public async Task ExcluirAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Senha))
            {
                Mensagem = "Digite sua senha para confirmar.";
                return;
            }

            IsLoading = true;
            Mensagem = string.Empty;

            var resultado = await _excluirContaService.ExecuteAsync(Senha);

            if (resultado.Success)
            {
                Mensagem = "Conta excluída com sucesso.";
                await Task.Delay(1000);
                await _navigation.NavigateToLoginAsync();
            }
            else
            {
                Mensagem = resultado.MessageErro ?? "Erro ao excluir conta.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao excluir conta.");
            Mensagem = "Erro ao processar exclusão.";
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
