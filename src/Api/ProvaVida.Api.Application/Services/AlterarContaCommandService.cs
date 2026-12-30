using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Validators;
using ProvaVida.Api.Domain.Interfaces;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Application.Services;

/// <summary>
/// Serviço de aplicação para alteração de dados de conta do usuário.
/// </summary>
/// <remarks>
/// Orquestra validação, comparação de senhas, atualização no banco e revogação de tokens.
/// Se uma nova senha é fornecida, o serviço revoga todos os refresh tokens do usuário
/// forçando re-autenticação em qualquer outro device.
/// </remarks>
public class AlterarContaCommandService : IAlterarContaCommandService
{
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ILogger<AlterarContaCommandService> _logger;

    /// <summary>
    /// Inicializa o serviço com suas dependências.
    /// </summary>
    public AlterarContaCommandService(
        IUsuarioRepository usuarioRepository,
        IRefreshTokenRepository refreshTokenRepository,
        ILogger<AlterarContaCommandService> logger)
    {
        _usuarioRepository = usuarioRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result<Usuario>> ExecuteAsync(Guid usuarioId, AlterarContaCommand command)
    {
        try
        {
            // Validação do comando
            var validator = new AlterarContaValidator();
            var validation = await validator.ValidateAsync(command);
            if (!validation.IsValid)
            {
                var erros = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
                return Result<Usuario>.Fail(erros);
            }

            // Busca o usuário
            var usuarioResult = await _usuarioRepository.GetByIdAsync(usuarioId);
            if (!usuarioResult.Success || usuarioResult.Data is null)
            {
                _logger.LogWarning("Tentativa de alterar conta de usuário não encontrado: {UsuarioId}", usuarioId);
                return Result<Usuario>.Fail("Usuário não encontrado.");
            }

            var usuario = usuarioResult.Data;

            // Verifica senha anterior usando comparação em tempo constante
            if (!PasswordHashHelper.Verify(command.SenhaHashAnterior, usuario.SenhaHash, usuario.SenhaSalt))
            {
                _logger.LogWarning("Tentativa de alterar conta com senha anterior incorreta para usuário {UsuarioId}.", usuarioId);
                return Result<Usuario>.Fail("Senha anterior incorreta.");
            }

            // Atualiza os dados
            usuario.Nome = command.Nome;
            usuario.Whatsapp = command.Whatsapp;
            usuario.ContatoEmergenciaNome = command.ContatoEmergenciaNome;
            usuario.ContatoEmergenciaEmail = command.ContatoEmergenciaEmail;
            usuario.ContatoEmergenciaWhatsapp = command.ContatoEmergenciaWhatsapp;
            usuario.AtualizadoEm = DateTimeOffset.UtcNow;

            // Se uma nova senha foi fornecida, atualiza e revoga todos os tokens
            if (!string.IsNullOrEmpty(command.SenhaHashNova))
            {
                var (senhaHashServidor, senhaSalt) = PasswordHashHelper.Hash(command.SenhaHashNova);
                usuario.SenhaHash = senhaHashServidor;
                usuario.SenhaSalt = senhaSalt;
            }

            // Persiste a alteração
            var atualizaResult = await _usuarioRepository.UpsertAsync(usuario);
            if (!atualizaResult.Success)
            {
                _logger.LogError("Falha ao atualizar usuário {UsuarioId}: {Erro}", usuarioId, atualizaResult.MessageErro);
                return Result<Usuario>.Fail(atualizaResult.MessageErro);
            }

            // Se a senha foi alterada, revoga todos os refresh tokens deste usuário
            if (!string.IsNullOrEmpty(command.SenhaHashNova))
            {
                try
                {
                    await _refreshTokenRepository.RevokeAllByUsuarioIdAsync(usuarioId);
                    _logger.LogInformation("Revogados todos os refresh tokens do usuário {UsuarioId} após alteração de senha.", usuarioId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erro ao revogar refresh tokens após alteração de senha para usuário {UsuarioId}.", usuarioId);
                    // Não falha a operação — a senha foi alterada com sucesso
                }
            }

            _logger.LogInformation("Conta do usuário {UsuarioId} alterada com sucesso.", usuarioId);
            return Result<Usuario>.Ok(usuario);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao alterar conta do usuário {UsuarioId}.", usuarioId);
            return Result<Usuario>.Fail("Erro interno ao processar a alteração de conta.");
        }
    }
}
