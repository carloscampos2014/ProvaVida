using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Lembretes;

namespace ProvaVida.Mobile.App.ViewModels;

/// <summary>
/// ViewModel da tela de Login. Coordena validação de conectividade, chamada ao
/// <see cref="IAuthMobileService"/> e navegação pós-autenticação.
/// </summary>
public partial class LoginViewModel : ObservableObject
{
    private readonly IAuthMobileService _authService;
    private readonly IPermissaoLembretesService _permissaoLembretes;
    private readonly ILogger<LoginViewModel> _logger;

    /// <summary>Inicializa o ViewModel com as dependências necessárias.</summary>
    public LoginViewModel(
        IAuthMobileService authService,
        IPermissaoLembretesService permissaoLembretes,
        ILogger<LoginViewModel> logger)
    {
        _authService = authService;
        _permissaoLembretes = permissaoLembretes;
        _logger = logger;
    }

    /// <summary>E-mail digitado pelo usuário.</summary>
    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    /// <summary>Senha digitada pelo usuário (texto puro — hash gerado no serviço).</summary>
    [ObservableProperty]
    public partial string Senha { get; set; } = string.Empty;

    /// <summary>Indica que uma operação está em andamento (exibe ActivityIndicator).</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Mensagem de erro exibida abaixo do formulário. Vazio = sem erro.</summary>
    [ObservableProperty]
    public partial string MensagemErro { get; set; } = string.Empty;

    /// <summary>
    /// Valida conectividade, chama o serviço de autenticação e navega para Check-in em caso de sucesso.
    /// RF-203: sem internet → exibir erro e encerrar; erro de credenciais → exibir mensagem e manter tela.
    /// </summary>
    [RelayCommand]
    private async Task LoginAsync()
    {
        MensagemErro = string.Empty;

        // RF-203.2 — sem internet: exibir erro e encerrar o app
        if (Connectivity.NetworkAccess != NetworkAccess.Internet)
        {
            MensagemErro = "Sem conexão com a internet. O app será encerrado.";
            await Task.Delay(2000);
            Microsoft.Maui.Controls.Application.Current?.Quit();
            return;
        }

        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Senha))
        {
            MensagemErro = "Preencha e-mail e senha.";
            return;
        }

        IsLoading = true;
        try
        {
            // RF-203.3 — hash SHA-256 é gerado dentro do AuthMobileService
            var resultado = await _authService.LoginAsync(Email, Senha);

            if (resultado.Success)
            {
                // RF-606.1 — primeiro login: explicar e pedir a permissão de
                // notificação dos lembretes (best-effort, não bloqueia). Os
                // alarmes já foram agendados no AuthMobileService.LoginAsync
                // (task 6.3); se a permissão for negada, eles continuam
                // agendados e passam a exibir se ela for concedida depois.
                await _permissaoLembretes.SolicitarSeNecessarioAsync();

                // RF-203.4 — dados e tokens já foram persistidos pelo serviço; navegar para Check-in
                await Shell.Current.GoToAsync("//CheckinPage");
            }
            else
            {
                // RF-203.5 — credenciais inválidas
                MensagemErro = "Login ou senha inválidos.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado durante o login.");
            MensagemErro = "Ocorreu um erro inesperado. Tente novamente.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Navega para a tela de Cadastro.</summary>
    [RelayCommand]
    private async Task IrParaCadastroAsync()
    {
        await Shell.Current.GoToAsync("//CadastroPage");
    }
}
