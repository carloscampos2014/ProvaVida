namespace ProvaVida.Api.Application.Commands;

/// <summary>Command para enviar heartbeat de prova de vida do usuário.</summary>
public record EnviarHeartbeatCommand(
    Guid UsuarioId,
    DateTime RecebidoEm
);