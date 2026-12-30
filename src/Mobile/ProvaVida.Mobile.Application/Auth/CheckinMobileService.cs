using System.Net;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.Application.Services;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Application.Auth;

/// <summary>
/// Implementação de <see cref="ICheckinMobileService"/> com estratégia offline-first.
/// </summary>
public class CheckinMobileService : ICheckinMobileService
{
    private readonly ISessionManager _sessionManager;
    private readonly ICheckinRepository _checkinRepository;
    private readonly ILocationService _locationService;
    private readonly IConnectivityService _connectivityService;
    private readonly IDeviceInfoService _deviceInfoService;
    private readonly ITokenManager _tokenManager;
    private readonly IApiClient _apiClient;
    private readonly ILembreteCheckinService _lembretes;
    private readonly ILogger<CheckinMobileService> _logger;

    public CheckinMobileService(
        ISessionManager sessionManager,
        ICheckinRepository checkinRepository,
        ILocationService locationService,
        IConnectivityService connectivityService,
        IDeviceInfoService deviceInfoService,
        ITokenManager tokenManager,
        IApiClient apiClient,
        ILembreteCheckinService lembretes,
        ILogger<CheckinMobileService> logger)
    {
        _sessionManager = sessionManager;
        _checkinRepository = checkinRepository;
        _locationService = locationService;
        _connectivityService = connectivityService;
        _deviceInfoService = deviceInfoService;
        _tokenManager = tokenManager;
        _apiClient = apiClient;
        _lembretes = lembretes;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Result<Checkin?>> GetCheckinHojeAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null)
            return Result<Checkin?>.Fail("Nenhum usuário logado.");

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var resultado = await _checkinRepository.GetByUsuarioIdAndDataAsync(usuario.Id, hoje);

        return resultado.Success
            ? Result<Checkin?>.Ok(resultado.Data)
            : Result<Checkin?>.Ok(null);
    }

    /// <inheritdoc/>
    public async Task<Result<Checkin>> RegistrarAsync()
    {
        // 1. Capturar localização
        var localizacaoResult = await _locationService.GetCurrentLocationAsync();
        if (!localizacaoResult.Success)
            return Result<Checkin>.Fail(localizacaoResult.MessageErro);

        // 2. Obter usuário da sessão local
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null)
            return Result<Checkin>.Fail("Nenhum usuário logado.");

        // 3. Verificar duplicata no SQLite
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var checkinExistente = await _checkinRepository.GetByUsuarioIdAndDataAsync(usuario.Id, hoje);
        if (checkinExistente.Success)
        {
            _logger.LogInformation("Check-in do dia já existe no SQLite para usuário {UsuarioId}.", usuario.Id);

            // Fase 6 (RF-604.1): mesmo já existindo check-in hoje, recalcula
            // para o estado/alarmes refletirem D = hoje (idempotente).
            await _lembretes.RecalcularAsync(usuario.Id);

            return Result<Checkin>.Ok(checkinExistente.Data!);
        }

        // 4. Montar entidade com Sincronizado=false
        var (latitude, longitude) = localizacaoResult.Data;
        var checkin = new Checkin
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuario.Id,
            Data = hoje,
            Latitude = latitude,
            Longitude = longitude,
            IdentificacaoAparelho = _deviceInfoService.GetIdentificacaoAparelho(),
            Sincronizado = false,
            CriadoEm = DateTimeOffset.UtcNow
        };

        // 5. Salvar no SQLite com Sincronizado=false (offline-first)
        await _checkinRepository.UpsertAsync(checkin);
        _logger.LogInformation("Check-in salvo localmente para usuário {UsuarioId}.", usuario.Id);

        // 6. Sincronizar com a API se houver internet
        if (_connectivityService.IsInternetAvailable)
        {
            try
            {
                var accessToken = await _tokenManager.GetAccessTokenAsync();
                if (!string.IsNullOrEmpty(accessToken))
                {
                    var request = new CheckinRequest(
                        checkin.Data,
                        checkin.Latitude,
                        checkin.Longitude,
                        checkin.IdentificacaoAparelho);

                    await _apiClient.PostAsync<CheckinRequest, CheckinResponse>("checkins", request, accessToken);

                    // Sucesso: marcar como sincronizado no SQLite
                    checkin.Sincronizado = true;
                    await _checkinRepository.UpsertAsync(checkin);
                    _logger.LogInformation("Check-in sincronizado com a API para usuário {UsuarioId}.", usuario.Id);
                }
                else
                {
                    _logger.LogWarning("Não foi possível obter token para sincronizar check-in de {UsuarioId}.", usuario.Id);
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
            {
                // 409 Conflict: já existe no servidor — marcar como sincronizado localmente
                checkin.Sincronizado = true;
                await _checkinRepository.UpsertAsync(checkin);
                _logger.LogInformation(
                    "Check-in já existe no servidor (409) para usuário {UsuarioId}. Marcado como Sincronizado=true.",
                    usuario.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Falha ao sincronizar check-in com a API para usuário {UsuarioId}. Mantendo Sincronizado=false.",
                    usuario.Id);
            }
        }
        else
        {
            _logger.LogInformation(
                "Sem internet. Check-in salvo localmente para usuário {UsuarioId}. Sincronizado=false.",
                usuario.Id);
        }

        // Fase 6 (RF-604.1): check-in salvo localmente (online ou offline)
        // recalcula os lembretes com D = hoje — nada às 20h de hoje.
        // Best-effort: falha de lembrete nunca bloqueia o check-in.
        await _lembretes.RecalcularAsync(usuario.Id);

        return Result<Checkin>.Ok(checkin);
    }
}
