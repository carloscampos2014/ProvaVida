using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Validators;
using ProvaVida.Api.Domain.Interfaces;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Application.Services;

/// <summary>
/// Serviço de aplicação para exclusão de conta do usuário.
/// </summary>
/// <remarks>
/// Orquestra validação, comparação de senhas, e remoção em cascata de todos os dados do usuário.
/// A operação é irreversível.
/// </remarks>
public class ExcluirContaCommandService : IExcluirContaCommandService
{
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ICheckinRepository _checkinRepository;
    private readonly ILogger<ExcluirContaCommandService> _logger;

    /// <summary>
    /// Inicializa o serviço com suas dependências.
    /// </summary>
    public ExcluirContaCommandService(
        IUsuarioRepository usuarioRepository,
        IRefreshTokenRepository refreshTokenRepository,
        ICheckinRepository checkinRepository,
        ILogger<ExcluirContaCommandService> logger)
    {
        _usuarioRepository = usuarioRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _checkinRepository = checkinRepository;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result> ExecuteAsync(Guid usuarioId, ExcluirContaCommand command)
    {
        try
        {
            // Validação do comando
            var validator = new ExcluirContaValidator();
            var validation = await validator.ValidateAsync(command);
            if (!validation.IsValid)
            {
                var erros = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
                return Result.Fail(erros);
            }

            // Busca o usuário
            var usuarioResult = await _usuarioRepository.GetByIdAsync(usuarioId);
            if (!usuarioResult.Success || usuarioResult.Data is null)
            {
                _logger.LogWarning("Tentativa de excluir conta de usuário não encontrado: {UsuarioId}", usuarioId);
                return Result.Fail("Usuário não encontrado.");
            }

            var usuario = usuarioResult.Data;

            // Verifica senha anterior usando comparação em tempo constante
            if (!PasswordHashHelper.Verify(command.SenhaHashAnterior, usuario.SenhaHash, usuario.SenhaSalt))
            {
                _logger.LogWarning("Tentativa de excluir conta com senha incorreta para usuário {UsuarioId}.", usuarioId);
                return Result.Fail("Senha incorreta.");
            }

            // Remoção em cascata (ordem importa para manter referencial integrity)
            try
            {
                // 1. Remove todos os refresh tokens do usuário
                await _refreshTokenRepository.RevokeAllByUsuarioIdAsync(usuarioId);
                _logger.LogInformation("Removidos refresh tokens do usuário {UsuarioId}.", usuarioId);

                // 2. Remove todos os check-ins do usuário
                var checkinsResult = await _checkinRepository.DeleteByUsuarioIdAsync(usuarioId);
                if (!checkinsResult.Success)
                {
                    _logger.LogError("Falha ao remover check-ins do usuário {UsuarioId}: {Erro}", usuarioId, checkinsResult.MessageErro);
                    return Result.Fail(checkinsResult.MessageErro);
                }
                _logger.LogInformation("Removidos check-ins do usuário {UsuarioId}.", usuarioId);

                // 3. Remove o usuário
                var deleteResult = await _usuarioRepository.DeleteAsync(usuarioId);
                if (!deleteResult.Success)
                {
                    _logger.LogError("Falha ao excluir usuário {UsuarioId}: {Erro}", usuarioId, deleteResult.MessageErro);
                    return Result.Fail(deleteResult.MessageErro);
                }

                _logger.LogInformation("Usuário {UsuarioId} excluído com sucesso junto com todos os seus dados.", usuarioId);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro durante remoção em cascata do usuário {UsuarioId}.", usuarioId);
                return Result.Fail("Erro ao excluir dados da conta.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao excluir conta do usuário {UsuarioId}.", usuarioId);
            return Result.Fail("Erro interno ao processar a exclusão da conta.");
        }
    }
}
