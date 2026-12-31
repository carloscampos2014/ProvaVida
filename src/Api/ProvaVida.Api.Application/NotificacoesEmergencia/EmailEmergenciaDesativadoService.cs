using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Implementação do canal de e-mail quando não há credencial configurada
/// (RF-708.2): devolve <see cref="StatusEnvioEmail.Desativado"/> sem tocar a
/// rede, para a API subir e funcionar normalmente sem <c>EMAIL_*</c>.
/// </summary>
public sealed class EmailEmergenciaDesativadoService : IEmailEmergenciaService
{
    private readonly ILogger<EmailEmergenciaDesativadoService> _logger;

    /// <summary>Inicializa o serviço desativado.</summary>
    public EmailEmergenciaDesativadoService(ILogger<EmailEmergenciaDesativadoService> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("acionamento ao contato");

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("aviso ao usuário");

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("aviso de retorno");

    private Task<ResultadoEnvioEmail> DesativadoAsync(string tipo)
    {
        _logger.LogWarning(
            "E-mail de emergência ({Tipo}) não enviado: canal desativado, credencial EMAIL_* não configurada.",
            tipo);
        return Task.FromResult(ResultadoEnvioEmail.Desativado());
    }
}
