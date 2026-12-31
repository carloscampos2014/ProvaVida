using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Implementação do canal de WhatsApp quando não há credencial Twilio ou
/// template aprovado configurado (RF-708.2): devolve
/// <see cref="StatusEnvioWhatsApp.Desativado"/> sem tocar a rede, para a API
/// subir e funcionar normalmente enquanto conta/template não existem.
/// </summary>
public sealed class WhatsAppEmergenciaDesativadoService : IWhatsAppEmergenciaService
{
    private readonly ILogger<WhatsAppEmergenciaDesativadoService> _logger;

    /// <summary>Inicializa o serviço desativado.</summary>
    public WhatsAppEmergenciaDesativadoService(
        ILogger<WhatsAppEmergenciaDesativadoService> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("acionamento ao contato");

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("aviso ao usuário");

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("aviso de retorno");

    private Task<ResultadoEnvioWhatsApp> DesativadoAsync(string tipo)
    {
        _logger.LogWarning(
            "WhatsApp de emergência ({Tipo}) não enviado: canal desativado, " +
            "credencial/template TWILIO_* não configurado.",
            tipo);
        return Task.FromResult(ResultadoEnvioWhatsApp.Desativado());
    }
}
