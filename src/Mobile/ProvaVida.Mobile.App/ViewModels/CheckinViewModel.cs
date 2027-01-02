using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.App.ViewModels;

/// <summary>
/// ViewModel da tela de Check-in. Coordena a leitura do estado atual do check-in,
/// a lista de check-ins recentes e o registro de novos check-ins.
/// </summary>
public partial class CheckinViewModel : ObservableObject
{
    private readonly ICheckinMobileService _checkinService;
    private readonly ICheckinRepository _checkinRepository;
    private readonly ISessionManager _sessionManager;
    private readonly ILogger<CheckinViewModel> _logger;

    /// <summary>Inicializa o ViewModel com as dependências necessárias.</summary>
    public CheckinViewModel(
        ICheckinMobileService checkinService,
        ICheckinRepository checkinRepository,
        ISessionManager sessionManager,
        ILogger<CheckinViewModel> logger)
    {
        _checkinService = checkinService;
        _checkinRepository = checkinRepository;
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <summary>Primeiro nome do usuário logado para a saudação.</summary>
    [ObservableProperty]
    public partial string NomeUsuario { get; set; } = string.Empty;

    /// <summary>Check-in do dia atual, ou null se nenhum registrado.</summary>
    [ObservableProperty]
    public partial Checkin? CheckinHoje { get; set; }

    /// <summary>Indica que uma operação está em andamento (exibe ActivityIndicator).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FazerCheckinCommand))]
    public partial bool IsLoading { get; set; }

    /// <summary>Mensagem de erro exibida. Vazio = sem mensagem.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string MensagemErro { get; set; } = string.Empty;

    /// <summary>Indica se há erro visível.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(MensagemErro);

    /// <summary>True quando já existe check-in do dia (muda cor do botão para verde).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FazerCheckinCommand))]
    public partial bool JaFezCheckin { get; set; }

    /// <summary>Lista de check-ins recentes formatados para exibição (ex: "18/11/2026  14:30").</summary>
    [ObservableProperty]
    public partial List<string> CheckInsRecentes { get; set; } = new();

    /// <summary>
    /// Registra o check-in do dia: captura localização, salva no SQLite
    /// e sincroniza com a API se houver internet.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFazerCheckin))]
    private async Task FazerCheckinAsync()
    {
        MensagemErro = string.Empty;
        IsLoading = true;
        try
        {
            var resultado = await _checkinService.RegistrarAsync();
            if (resultado.Success)
            {
                CheckinHoje = resultado.Data;
                JaFezCheckin = true;
                await CarregarRecentesAsync();
            }
            else
            {
                MensagemErro = resultado.MessageErro;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao registrar check-in.");
            MensagemErro = "Ocorreu um erro inesperado. Tente novamente.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Predicado de habilitação do botão: habilitado apenas quando não está carregando
    /// e ainda não foi feito check-in hoje.
    /// </summary>
    private bool CanFazerCheckin() => !IsLoading && !JaFezCheckin;

    /// <summary>
    /// Carrega o estado do check-in do dia e histórico recente a partir do SQLite local.
    /// Chamado automaticamente pela <c>CheckinPage</c> no OnAppearing.
    /// </summary>
    [RelayCommand]
    public async Task CarregarEstadoAsync()
    {
        MensagemErro = string.Empty;
        IsLoading = true;
        try
        {
            var usuario = await _sessionManager.GetCurrentUserAsync();
            if (usuario is not null && !string.IsNullOrWhiteSpace(usuario.Nome))
            {
                NomeUsuario = usuario.Nome.Split(' ')[0];
            }

            var resultado = await _checkinService.GetCheckinHojeAsync();
            if (resultado.Success)
            {
                CheckinHoje = resultado.Data;
                JaFezCheckin = resultado.Data is not null;
            }
            else
            {
                MensagemErro = resultado.MessageErro;
            }

            await CarregarRecentesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao carregar estado do check-in.");
            MensagemErro = "Ocorreu um erro inesperado ao carregar os dados.";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task CarregarRecentesAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null) return;

        var todos = await _checkinRepository.GetByUsuarioIdAsync(usuario.Id);
        if (todos.Success && todos.Data is not null)
        {
            CheckInsRecentes = todos.Data
                .OrderByDescending(c => c.Data)
                .ThenByDescending(c => c.CriadoEm)
                .Take(30)
                .Select(c =>
                {
                    var hora = c.CriadoEm.LocalDateTime;
                    return $"{c.Data:dd/MM/yyyy}  {hora:HH:mm}";
                })
                .ToList();
        }
    }
}
