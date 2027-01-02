using System.Net;
using Microsoft.Extensions.Logging;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Utils;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;

namespace ProvaVida.Mobile.Application.Account;

/// <summary>
/// Implementação de <see cref="IAlterarContaMobileService"/>.
/// </summary>
public class AlterarContaMobileService : IAlterarContaMobileService
{
    private readonly IApiClient _apiClient;
    private readonly ISessionManager _sessionManager;
    private readonly ITokenManager _tokenManager;
    private readonly ILogger<AlterarContaMobileService> _logger;

    public AlterarContaMobileService(
        IApiClient apiClient,
        ISessionManager sessionManager,
        ITokenManager tokenManager,
        ILogger<AlterarContaMobileService> logger)
    {
        _apiClient = apiClient;
        _sessionManager = sessionManager;
        _tokenManager = tokenManager;
        _logger = logger;
    }

    public async Task<Result> ExecuteAsync(
        string novoNome,
        string novoWhatsapp,
        string contatoEmergenciaNome,
        string contatoEmergenciaEmail,
        string contatoEmergenciaWhatsapp,
        string senhaAnterior,
        string? senhaNova = null)
    {
        try
        {
            // Validação básica
            if (string.IsNullOrWhiteSpace(novoNome) || novoNome.Length > 100)
                return Result.Fail("Nome deve ter entre 1 e 100 caracteres.");

            if (!System.Text.RegularExpressions.Regex.IsMatch(novoWhatsapp, @"^\d{10,11}$"))
                return Result.Fail("WhatsApp deve conter 10 ou 11 dígitos numéricos.");

            if (string.IsNullOrWhiteSpace(contatoEmergenciaNome) || contatoEmergenciaNome.Length > 200)
                return Result.Fail("Nome do contato de emergência é obrigatório (máx. 200 caracteres).");

            if (string.IsNullOrWhiteSpace(contatoEmergenciaEmail)
                || !System.Net.Mail.MailAddress.TryCreate(contatoEmergenciaEmail, out _))
                return Result.Fail("E-mail do contato de emergência inválido.");

            if (!System.Text.RegularExpressions.Regex.IsMatch(contatoEmergenciaWhatsapp, @"^\d{10,11}$"))
                return Result.Fail("WhatsApp do contato deve conter 10 ou 11 dígitos numéricos.");

            if (string.IsNullOrWhiteSpace(senhaAnterior))
                return Result.Fail("Senha anterior é obrigatória.");

            // Obtém usuário e token atuais
            var usuarioAtual = await _sessionManager.GetCurrentUserAsync();
            if (usuarioAtual is null)
                return Result.Fail("Nenhuma sessão ativa.");

            // Token via TokenManager: renova silenciosamente se o access token
            // guardado já venceu (mesmo caminho do check-in).
            var accessToken = await _tokenManager.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(accessToken))
                return Result.Fail("Sessão expirada. Faça login novamente.");

            // Computa hashes
            var senhaHashAnterior = Sha256Helper.ComputeHash(senhaAnterior);
            var senhaHashNova = string.IsNullOrEmpty(senhaNova) ? null : Sha256Helper.ComputeHash(senhaNova);

            // Cria o request
            var request = new AlterarContaRequest(
                novoNome, novoWhatsapp,
                contatoEmergenciaNome, contatoEmergenciaEmail, contatoEmergenciaWhatsapp,
                senhaHashAnterior, senhaHashNova);

            // Chama a API — PUT /account com access token
            var response = await _apiClient.PutAsync<AlterarContaRequest, UsuarioDto>(
                "account",
                request,
                accessToken);

            if (response is null)
            {
                _logger.LogWarning("API retornou resposta nula na alteração de conta.");
                return Result.Fail("Falha ao atualizar conta. Tente novamente.");
            }

            // Atualiza os dados locais
            var usuarioAtualizado = new Usuario
            {
                Id = response.Id,
                Nome = response.Nome,
                Email = response.Email,
                Whatsapp = response.Whatsapp,
                SenhaHash = senhaHashAnterior,
                ContatoEmergenciaNome = response.ContatoEmergenciaNome,
                ContatoEmergenciaEmail = response.ContatoEmergenciaEmail,
                ContatoEmergenciaWhatsapp = response.ContatoEmergenciaWhatsapp,
                CriadoEm = response.CriadoEm,
                AtualizadoEm = response.AtualizadoEm
            };

            // Se nova senha foi fornecida, atualiza o hash local também
            if (!string.IsNullOrEmpty(senhaNova))
                usuarioAtualizado.SenhaHash = senhaHashNova!;

            await _sessionManager.SaveSessionAsync(usuarioAtualizado, usuarioAtualizado.SenhaHash);
            _logger.LogInformation("Conta alterada com sucesso.");
            return Result.Ok();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("Falha ao alterar conta: senha anterior incorreta.");
            return Result.Fail("Senha anterior incorreta.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            _logger.LogWarning("Falha ao alterar conta: dados inválidos.");
            return Result.Fail("Dados inválidos.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning("Falha ao alterar conta: sessão expirada.");
            return Result.Fail("Sessão expirada. Faça login novamente.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao alterar conta.");
            return Result.Fail("Erro ao processar alteração. Tente novamente.");
        }
    }
}
