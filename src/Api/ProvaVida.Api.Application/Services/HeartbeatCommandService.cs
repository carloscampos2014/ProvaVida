using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Validators;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Application.Services;

/// <summary>
/// Serviço de aplicação para envio de heartbeat de prova de vida do usuário.
/// </summary>
/// <remarks>
/// Orquestra validação, verificação de usuário e persistência via <see cref="IHeartbeatRepository"/>.
/// Nunca lança exceção para fluxos de negócio esperados — retorna <see cref="Result"/> em todos os casos.
/// </remarks>
public class HeartbeatCommandService : IHeartbeatCommandService
{
    private readonly IHeartbeatRepository _repository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly ILogger<HeartbeatCommandService> _logger;

    /// <summary>Inicializa o serviço com suas dependências.</summary>
    public HeartbeatCommandService(
        IHeartbeatRepository repository,
        IUsuarioRepository usuarioRepository,
        ILogger<HeartbeatCommandService> logger)
    {
        _repository = repository;
        _usuarioRepository = usuarioRepository;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result> EnviarAsync(EnviarHeartbeatCommand command)
    {
        try
        {
            // Validação de entrada
            var validator = new EnviarHeartbeatValidator();
            var validation = await validator.ValidateAsync(command);
            if (!validation.IsValid)
            {
                var erros = string.Join("; ", validation.Errors.Select(e => e.ErrorMessage));
                _logger.LogWarning("Heartbeat inválido para usuário {UsuarioId}: {Erros}", command.UsuarioId, erros);
                return Result.Fail(erros);
            }

            // Verificar se usuário existe (RF-403.1)
            var usuarioResult = await _usuarioRepository.GetByIdAsync(command.UsuarioId);
            if (!usuarioResult.Success)
            {
                _logger.LogWarning("Usuário {UsuarioId} não encontrado para heartbeat.", command.UsuarioId);
                return Result.Fail("Usuário não encontrado");
            }

            // Criar entidade heartbeat
            var heartbeat = new Heartbeat
            {
                Id = Guid.NewGuid(),
                UsuarioId = command.UsuarioId,
                RecebidoEm = command.RecebidoEm,
                CriadoEm = DateTime.UtcNow
            };

            // Persistir heartbeat (RF-402.3)
            var resultado = await _repository.AddAsync(heartbeat);
            if (!resultado.Success)
            {
                _logger.LogError("Falha ao persistir heartbeat para usuário {UsuarioId}: {Erro}", command.UsuarioId, resultado.MessageErro);
                return Result.Fail(resultado.MessageErro);
            }

            _logger.LogInformation("Heartbeat {HeartbeatId} salvo para usuário {UsuarioId} em {RecebidoEm}.", heartbeat.Id, heartbeat.UsuarioId, heartbeat.RecebidoEm);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao processar heartbeat para usuário {UsuarioId}.", command.UsuarioId);
            return Result.Fail("Erro interno ao processar o heartbeat.");
        }
    }
}