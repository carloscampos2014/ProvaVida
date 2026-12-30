using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.Application.Navigation;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;
using Microsoft.Extensions.Logging;
using System.Net;

namespace ProvaVida.Mobile.Application.Services;

/// <summary>
/// Implementação de <see cref="ISyncService"/> com estratégia pull-primeiro.
/// </summary>
/// <remarks>
/// <para>
/// Pull: busca check-ins do servidor com data maior que o último offset registrado,
/// atualiza o SQLite local com <c>Sincronizado=true</c>.
/// </para>
/// <para>
/// Push: busca check-ins locais com <c>Sincronizado=false</c> e envia à API.
/// 409 Conflict é tratado como idempotência (já existe no servidor).
/// </para>
/// <para>
/// 404 Not Found em qualquer chamada dispara limpeza do SQLite e redirecionamento para Login (RF-403.1).
/// </para>
/// </remarks>
public class SyncService : ISyncService
{
    private const int MaxCheckinsPorPush = 50;

    private readonly ISessionManager _sessionManager;
    private readonly ICheckinRepository _checkinRepository;
    private readonly ITokenManager _tokenManager;
    private readonly IApiClient _apiClient;
    private readonly IAppNavigation _navigation;
    private readonly ILembreteCheckinService _lembretes;
    private readonly ILogger<SyncService> _logger;

    /// <summary>
    /// Inicializa o serviço de sincronismo com suas dependências.
    /// </summary>
    public SyncService(
        ISessionManager sessionManager,
        ICheckinRepository checkinRepository,
        ITokenManager tokenManager,
        IApiClient apiClient,
        IAppNavigation navigation,
        ILembreteCheckinService lembretes,
        ILogger<SyncService> logger)
    {
        _sessionManager = sessionManager;
        _checkinRepository = checkinRepository;
        _tokenManager = tokenManager;
        _apiClient = apiClient;
        _navigation = navigation;
        _lembretes = lembretes;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Result<IEnumerable<Checkin>>> PullAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null)
            return Result<IEnumerable<Checkin>>.Fail("Nenhum usuário logado.");

        var accessToken = await _tokenManager.GetAccessTokenAsync();
        if (string.IsNullOrEmpty(accessToken))
            return Result<IEnumerable<Checkin>>.Fail("Não foi possível obter token de acesso.");

        try
        {
            // Offset: usar DateTime.MinValue para buscar tudo na primeira sync
            var offsetData = DateTime.MinValue;
            var endpoint = $"sync?offsetData={Uri.EscapeDataString(offsetData.ToString("O"))}";

            var response = await _apiClient.GetAsync<SyncPullResponseWrapper>(endpoint, accessToken);

            // Verificar se a resposta indica account-deleted
            if (response?.Status == "account-deleted")
            {
                _logger.LogWarning("Pull: conta deletada no servidor para {UsuarioId}. Limpando SQLite.", usuario.Id);
                await TratarContaDeletadaAsync();
                return Result<IEnumerable<Checkin>>.Fail("account-deleted");
            }

            if (response?.Data is null || !response.Data.Any())
            {
                _logger.LogInformation("Pull: nenhum check-in pendente no servidor para {UsuarioId}.", usuario.Id);

                // Fase 6 (RF-604.2): sync pull concluído recalcula os
                // lembretes mesmo sem novidade (idempotente, best-effort).
                await _lembretes.RecalcularAsync(usuario.Id);

                return Result<IEnumerable<Checkin>>.Ok(Enumerable.Empty<Checkin>());
            }

            var checkinsRecebidos = new List<Checkin>();
            foreach (var item in response.Data)
            {
                var checkin = new Checkin
                {
                    Id = Guid.NewGuid(),
                    UsuarioId = item.UsuarioId,
                    Data = item.Data,
                    Latitude = item.Latitude,
                    Longitude = item.Longitude,
                    IdentificacaoAparelho = item.IdentificacaoAparelho,
                    Sincronizado = true,
                    CriadoEm = DateTimeOffset.UtcNow
                };

                // Verificar se já existe localmente antes de salvar
                var existente = await _checkinRepository.GetByUsuarioIdAndDataAsync(checkin.UsuarioId, checkin.Data);
                if (!existente.Success)
                {
                    await _checkinRepository.UpsertAsync(checkin);
                    checkinsRecebidos.Add(checkin);
                }
            }

            _logger.LogInformation("Pull: {Count} check-ins recebidos do servidor para {UsuarioId}.", checkinsRecebidos.Count, usuario.Id);

            // Fase 6 (RF-604.2): check-in vindo de outro aparelho recalcula
            // os lembretes locais. Best-effort.
            await _lembretes.RecalcularAsync(usuario.Id);

            return Result<IEnumerable<Checkin>>.Ok(checkinsRecebidos);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            _logger.LogWarning("Pull: conta deletada no servidor para {UsuarioId}. Limpando SQLite.", usuario.Id);
            await TratarContaDeletadaAsync();
            return Result<IEnumerable<Checkin>>.Fail("account-deleted");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pull: erro ao sincronizar check-ins para {UsuarioId}.", usuario?.Id);
            return Result<IEnumerable<Checkin>>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<Result> PushAsync()
    {
        var usuario = await _sessionManager.GetCurrentUserAsync();
        if (usuario is null)
            return Result.Fail("Nenhum usuário logado.");

        var pendentesResult = await _checkinRepository.GetPendingSyncAsync();
        if (!pendentesResult.Success || pendentesResult.Data is null)
            return Result.Fail("Erro ao buscar check-ins pendentes.");

        var pendentes = pendentesResult.Data.Take(MaxCheckinsPorPush).ToList();
        if (pendentes.Count == 0)
        {
            _logger.LogInformation("Push: nenhum check-in pendente para {UsuarioId}.", usuario.Id);
            return Result.Ok();
        }

        var accessToken = await _tokenManager.GetAccessTokenAsync();
        if (string.IsNullOrEmpty(accessToken))
            return Result.Fail("Não foi possível obter token de acesso.");

        _logger.LogInformation("Push: enviando {Count} check-in(s) pendente(s) para {UsuarioId}.", pendentes.Count, usuario.Id);

        foreach (var checkin in pendentes)
        {
            try
            {
                var request = new SyncPushRequest(
                    UsuarioId: checkin.UsuarioId,
                    Data: checkin.Data,
                    Latitude: checkin.Latitude,
                    Longitude: checkin.Longitude,
                    IdentificacaoAparelho: checkin.IdentificacaoAparelho);

                var response = await _apiClient.PostAsync<SyncPushRequest, SyncPushResponseWrapper>("sync", request, accessToken);

                // Verificar se a resposta indica account-deleted
                if (response?.Status == "account-deleted")
                {
                    _logger.LogWarning("Push: conta deletada no servidor para {UsuarioId}. Limpando SQLite.", usuario.Id);
                    await TratarContaDeletadaAsync();
                    return Result.Fail("account-deleted");
                }

                // Sucesso: marcar como sincronizado
                checkin.Sincronizado = true;
                await _checkinRepository.UpsertAsync(checkin);
                _logger.LogInformation("Push: check-in {Data} sincronizado para {UsuarioId}.", checkin.Data, checkin.UsuarioId);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
            {
                // 409: já existe no servidor — idempotência (RF-401.6)
                checkin.Sincronizado = true;
                await _checkinRepository.UpsertAsync(checkin);
                _logger.LogInformation("Push: check-in {Data} já existe no servidor (409). Marcado como sincronizado.", checkin.Data);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Push: conta deletada no servidor para {UsuarioId}. Limpando SQLite.", usuario.Id);
                await TratarContaDeletadaAsync();
                return Result.Fail("account-deleted");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Push: erro ao sincronizar check-in {Data} para {UsuarioId}. Mantendo Sincronizado=false.", checkin.Data, checkin.UsuarioId);
                // Manter Sincronizado=false — tentará novamente na próxima execução
            }
        }

        return Result.Ok();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task TratarContaDeletadaAsync()
    {
        await _sessionManager.ClearSessionAsync();

        // Fase 6 (RF-605.2): conta deletada no servidor cancela os lembretes
        // e apaga o estado, como na exclusão feita no próprio aparelho.
        await _lembretes.CancelarAsync(apagarEstado: true);

        await _navigation.NavigateToLoginAsync();
    }

    /// <summary>Wrapper para deserialização do response de pull.</summary>
    private record SyncPullResponseWrapper(string Status, IEnumerable<SyncPullResponse> Data);

    /// <summary>Wrapper para deserialização do response de push.</summary>
    private record SyncPushResponseWrapper(string Status);
}
