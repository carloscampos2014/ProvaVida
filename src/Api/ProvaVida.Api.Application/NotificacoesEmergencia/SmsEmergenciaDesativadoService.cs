using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Implementação do canal de SMS quando não há credencial Twilio ou
/// remetente configurado (RF-708.2): devolve
/// <see cref="StatusEnvioSms.Desativado"/> sem tocar a rede, para a API
/// subir e funcionar normalmente enquanto a conta não existe.
/// </summary>
public sealed class SmsEmergenciaDesativadoService : ISmsEmergenciaService
{
    private readonly ILogger<SmsEmergenciaDesativadoService> _logger;
    private readonly IReadOnlyList<string>? _faltantes;

    /// <summary>Inicializa o serviço desativado.</summary>
    public SmsEmergenciaDesativadoService(
        ILogger<SmsEmergenciaDesativadoService> logger,
        IReadOnlyList<string>? faltantes = null)
    {
        _logger = logger;
        _faltantes = faltantes;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("acionamento ao contato");

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("aviso de retorno");

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        DesativadoAsync("teste do Admin");

    private Task<ResultadoEnvioSms> DesativadoAsync(string tipo)
    {
        _logger.LogWarning(
            "SMS de emergência ({Tipo}) não enviado: canal desativado, " +
            "credencial/remetente TWILIO_* não configurado.",
            tipo);
        return Task.FromResult(ResultadoEnvioSms.Desativado(_faltantes));
    }
}
