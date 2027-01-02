using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Implementação Twilio do canal de SMS da Fase 7 (task 7.3). Monta o texto
/// aprovado de cada envio (RF-706), normaliza o destino para E.164 antes
/// de tocar a rede (reaproveitando <see cref="TelefoneE164"/> da 7.2),
/// aplica timeout próprio e traduz qualquer falha de provedor para
/// <see cref="ResultadoEnvioSms"/> — sem lançar exceção e sem logar
/// credencial nem corpo (destino sempre mascarado).
/// </summary>
public sealed class TwilioSmsEmergenciaService : ISmsEmergenciaService
{
    private readonly SmsEmergenciaOptions _options;
    private readonly ITransporteSms _transporte;
    private readonly ILogger<TwilioSmsEmergenciaService> _logger;

    /// <summary>
    /// Inicializa o serviço. Único construtor público de propósito: o
    /// registro no DI é por factory explícita no Program.cs, sem ambiguidade
    /// de resolução (lição do LicenseManager, PR #363).
    /// </summary>
    public TwilioSmsEmergenciaService(
        SmsEmergenciaOptions options,
        ITransporteSms transporte,
        ILogger<TwilioSmsEmergenciaService> logger)
    {
        _options = options;
        _transporte = transporte;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesSmsEmergencia.TextoAcionamentoContato(nomeUsuario),
            "acionamento ao contato",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesSmsEmergencia.TextoRetornoContato(nomeUsuario, dataRetorno),
            "aviso de retorno",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioSms> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesTesteEnvio.TextoSms,
            "teste do Admin",
            cancellationToken);

    private async Task<ResultadoEnvioSms> EnviarAsync(
        string destino,
        string texto,
        string tipo,
        CancellationToken cancellationToken)
    {
        if (!TelefoneE164.TryNormalizar(destino, out var destinoE164))
        {
            _logger.LogWarning(
                "SMS de emergência ({Tipo}) não enviado: destino inválido {Destino}.",
                tipo, MascararDestino(destino));
            return ResultadoEnvioSms.Falhou("Destino de SMS inválido.");
        }

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(_options.TimeoutSegundos));
        using var vinculado = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        try
        {
            var provedorId = await _transporte.EnviarTextoAsync(
                destinoE164, texto, vinculado.Token);
            _logger.LogInformation(
                "SMS de emergência ({Tipo}) enviado para {Destino}.",
                tipo, MascararDestino(destinoE164));
            return ResultadoEnvioSms.Enviado(provedorId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelamento do chamador não é falha do canal: propaga.
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning(
                "SMS de emergência ({Tipo}) para {Destino} estourou o timeout de {Timeout}s.",
                tipo, MascararDestino(destinoE164), _options.TimeoutSegundos);
            return ResultadoEnvioSms.Falhou(
                $"Timeout de {_options.TimeoutSegundos}s ao enviar SMS.");
        }
        catch (Exception ex)
        {
            // Só tipo + mensagem do provedor: sem credencial, sem corpo.
            _logger.LogWarning(
                "SMS de emergência ({Tipo}) para {Destino} falhou: {Erro}",
                tipo, MascararDestino(destinoE164), ex.Message);
            return ResultadoEnvioSms.Falhou($"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// Mascara o destino para log: DDD + últimos 4 dígitos
    /// (<c>+55 (11) *****-4321</c>); entrada irreconhecível vira <c>***</c>.
    /// </summary>
    internal static string MascararDestino(string destino)
    {
        var digitos = new string(destino.Where(char.IsAsciiDigit).ToArray());
        if (digitos.Length < 10)
            return "***";
        var nacional = digitos.StartsWith("55", StringComparison.Ordinal)
                       && digitos.Length > 11
            ? digitos[2..]
            : digitos;
        return $"+55 ({nacional[..2]}) *****-{nacional[^4..]}";
    }
}
