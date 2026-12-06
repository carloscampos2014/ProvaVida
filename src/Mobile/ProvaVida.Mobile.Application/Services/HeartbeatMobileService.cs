using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Navigation;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;
using System.Net;

namespace ProvaVida.Mobile.Application.Services;

/// <summary>
/// Implementação de <see cref="IHeartbeatMobileService"/> que envia sinal de vida ao servidor
/// e persiste o heartbeat no SQLite local.
/// </summary>
/// <remarks>
/// <para>
/// Fluxo:
/// <list type="number">
///   <item>Obter usuário logado via <see cref="ISessionManager"/>.</item>
///   <item>Obter token de acesso via <see cref="ITokenManager"/>.</item>
///   <item>Enviar <c>POST /heartbeat</c> com JWT e <see cref="HeartbeatRequest"/>.</item>
///   <item>Sucesso: salvar heartbeat no SQLite local.</item>
///   <item>404: conta deletada — limpar SQLite e redirecionar Login (RF-403).</item>
/// </list>
/// </para>
/// </remarks>
public class HeartbeatMobileService : IHeartbeatMobileService
{
    private readonly ISessionManager _sessionManager;
    private readonly IHeartbeatRepository _heartbeatRepository;
    private readonly ITokenManager _tokenManager;
    private readonly IApiClient _apiClient;
    private readonly IAppNavigation _navigation;
    private readonly ILogger<HeartbeatMobileService> _logger;

    /// <summary>
    /// Inicializa o serviço de heartbeat com suas dependências.
    /// </summary>
    public HeartbeatMobileService(
        ISessionManager sessionManager,
        IHeartbeatRepository heartbeatRepository,
        ITokenManager tokenManager,
        IApiClient apiClient,
        IAppNavigation navigation,
        ILogger<HeartbeatMobileService> logger)
    {
        _sessionManager = sessionManager;
        _heartbeatRepository = heartbeatRepository;
        _tokenManager = tokenManager;
        _apiClient = apiClient;
        _navigation = navigation;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Result> EnviarAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null)
            return Result.Fail("Nenhum usuário logado.");

        var accessToken = await _tokenManager.GetAccessTokenAsync();
        if (string.IsNullOrEmpty(accessToken))
            return Result.Fail("Não foi possível obter token de acesso.");

        try
        {
            var agora = DateTime.UtcNow;
            var request = new HeartbeatRequest(
                UsuarioId: usuario.Id,
                RecebidoEm: agora);

            var response = await _apiClient.PostAsync<HeartbeatRequest, HeartbeatResponse>(
                "heartbeat", request, accessToken);

            if (response is null)
            {
                _logger.LogWarning("Heartbeat: API retornou resposta nula para {UsuarioId}.", usuario.Id);
                return Result.Fail("Resposta inválida da API.");
            }

            // Salvar heartbeat no SQLite local (RF-402.4)
            var heartbeat = new Heartbeat
            {
                Id = Guid.NewGuid(),
                UsuarioId = usuario.Id,
                RecebidoEm = agora,
                CriadoEm = agora
            };

            await _heartbeatRepository.AddAsync(heartbeat);
            _logger.LogInformation("Heartbeat enviado e salvo localmente para {UsuarioId} em {RecebidoEm}.", usuario.Id, agora);
            return Result.Ok();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            _logger.LogWarning("Heartbeat: conta deletada no servidor para {UsuarioId}. Limpando SQLite.", usuario.Id);
            await _sessionManager.ClearSessionAsync();
            await _navigation.NavigateToLoginAsync();
            return Result.Fail("404");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Heartbeat: erro ao enviar para {UsuarioId}. Tentará novamente na próxima execução.", usuario.Id);
            return Result.Fail(ex.Message);
        }
    }
}
