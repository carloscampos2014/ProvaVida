using System.Net;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.Application.Utils;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Implementação de <see cref="IExcluirContaMobileService"/>.
/// </summary>
public class ExcluirContaMobileService : IExcluirContaMobileService
{
    private readonly IApiClient _apiClient;
    private readonly ISessionManager _sessionManager;
    private readonly ITokenRepository _tokenRepository;
    private readonly ITokenManager _tokenManager;
    private readonly ILembreteCheckinService _lembretes;
    private readonly ILogger<ExcluirContaMobileService> _logger;

    public ExcluirContaMobileService(
        IApiClient apiClient,
        ISessionManager sessionManager,
        ITokenRepository tokenRepository,
        ITokenManager tokenManager,
        ILembreteCheckinService lembretes,
        ILogger<ExcluirContaMobileService> logger)
    {
        _apiClient = apiClient;
        _sessionManager = sessionManager;
        _tokenRepository = tokenRepository;
        _tokenManager = tokenManager;
        _lembretes = lembretes;
        _logger = logger;
    }

    public async Task<Result> ExecuteAsync(string senhaAnterior)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(senhaAnterior))
                return Result.Fail("Senha é obrigatória para confirmar a exclusão.");

            // Obtém usuário e token atuais
            var usuarioAtual = await _sessionManager.GetCurrentUserAsync();
            if (usuarioAtual is null)
                return Result.Fail("Nenhuma sessão ativa.");

            // Token via TokenManager: renova silenciosamente se o access token
            // guardado já venceu (mesmo caminho do check-in).
            var accessToken = await _tokenManager.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(accessToken))
                return Result.Fail("Falha ao excluir. Senha incorreta ou sessão expirada.");

            // Computa hash da senha
            var senhaHash = Sha256Helper.ComputeHash(senhaAnterior);

            // Cria o request
            var request = new ExcluirContaRequest(senhaHash);

            // Chama a API — DELETE /account com access token
            await _apiClient.DeleteAsync<ExcluirContaRequest>(
                "account",
                request,
                accessToken);

            // Se chegou aqui, a exclusão foi bem-sucedida na API
            // Agora limpa os dados locais
            await _tokenRepository.DeleteByUsuarioIdAsync(usuarioAtual.Id);
            await _sessionManager.ClearSessionAsync();

            // Fase 6 (RF-605.2): exclusão cancela os lembretes e apaga o
            // estado do agendamento. Best-effort, como o restante da limpeza.
            await _lembretes.CancelarAsync(apagarEstado: true);

            _logger.LogInformation("Conta excluída com sucesso.");
            return Result.Ok();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("Falha ao excluir conta: senha incorreta.");
            return Result.Fail("Falha ao excluir. Senha incorreta ou sessão expirada.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            _logger.LogWarning("Falha ao excluir conta: dados inválidos.");
            return Result.Fail("Dados inválidos.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning("Falha ao excluir conta: sessão expirada.");
            return Result.Fail("Falha ao excluir. Senha incorreta ou sessão expirada.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao excluir conta.");
            return Result.Fail("Erro do servidor. Tente novamente.");
        }
    }
}
