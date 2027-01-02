using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Implementação Twilio do canal de WhatsApp da Fase 7 (task 7.2). Com
/// template aprovado configurado usa o template e as variáveis posicionais;
/// sem template manda o texto aprovado literal em texto livre, como a
/// backup-original fazia (RF-706). Normaliza o destino para E.164 antes de
/// tocar a rede, aplica timeout próprio e traduz qualquer falha de provedor
/// para <see cref="ResultadoEnvioWhatsApp"/> — sem lançar exceção e sem
/// logar credencial nem corpo (destino sempre mascarado).
/// </summary>
public sealed class TwilioWhatsAppEmergenciaService : IWhatsAppEmergenciaService
{
    private readonly WhatsAppEmergenciaOptions _options;
    private readonly ITransporteWhatsApp _transporte;
    private readonly ILogger<TwilioWhatsAppEmergenciaService> _logger;

    /// <summary>
    /// Inicializa o serviço. Único construtor público de propósito: o registro
    /// no DI é por factory explícita no Program.cs, sem ambiguidade de
    /// resolução (lição do LicenseManager, PR #363).
    /// </summary>
    public TwilioWhatsAppEmergenciaService(
        WhatsAppEmergenciaOptions options,
        ITransporteWhatsApp transporte,
        ILogger<TwilioWhatsAppEmergenciaService> logger)
    {
        _options = options;
        _transporte = transporte;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            _options.TemplateAcionamentoContato,
            TemplatesWhatsAppEmergencia.VariaveisAcionamentoContato(nomeUsuario),
            TemplatesWhatsAppEmergencia.TextoAcionamentoContato(nomeUsuario),
            "acionamento ao contato",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            _options.TemplateAvisoUsuario,
            TemplatesWhatsAppEmergencia.VariaveisAvisoUsuario(),
            TemplatesWhatsAppEmergencia.TextoAvisoUsuario,
            "aviso ao usuário",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            _options.TemplateRetornoContato,
            TemplatesWhatsAppEmergencia.VariaveisRetornoContato(nomeUsuario, dataRetorno),
            TemplatesWhatsAppEmergencia.TextoRetornoContato(nomeUsuario, dataRetorno),
            "aviso de retorno",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioWhatsApp> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        // Sem template de teste, texto livre de teste — como a
        // backup-original; template continua aceito se configurado.
        EnviarAsync(
            destino,
            _options.TemplateTeste,
            [],
            TemplatesTesteEnvio.TextoWhatsApp,
            "teste do Admin",
            cancellationToken);

    private async Task<ResultadoEnvioWhatsApp> EnviarAsync(
        string destino,
        string? templateId,
        IReadOnlyList<string> variaveis,
        string textoLivre,
        string tipo,
        CancellationToken cancellationToken)
    {
        if (!TelefoneE164.TryNormalizar(destino, out var destinoE164))
        {
            _logger.LogWarning(
                "WhatsApp de emergência ({Tipo}) não enviado: destino inválido {Destino}.",
                tipo, MascararDestino(destino));
            return ResultadoEnvioWhatsApp.Falhou("Destino de WhatsApp inválido.");
        }

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(_options.TimeoutSegundos));
        using var vinculado = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        try
        {
            var provedorId = string.IsNullOrWhiteSpace(templateId)
                ? await _transporte.EnviarTextoAsync(
                    destinoE164, textoLivre, vinculado.Token)
                : await _transporte.EnviarTemplateAsync(
                    destinoE164, templateId, variaveis, vinculado.Token);
            _logger.LogInformation(
                "WhatsApp de emergência ({Tipo}) enviado para {Destino}.",
                tipo, MascararDestino(destinoE164));
            return ResultadoEnvioWhatsApp.Enviado(provedorId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelamento do chamador não é falha do canal: propaga.
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning(
                "WhatsApp de emergência ({Tipo}) para {Destino} estourou o timeout de {Timeout}s.",
                tipo, MascararDestino(destinoE164), _options.TimeoutSegundos);
            return ResultadoEnvioWhatsApp.Falhou(
                $"Timeout de {_options.TimeoutSegundos}s ao enviar WhatsApp.");
        }
        catch (Exception ex)
        {
            // Só tipo + mensagem do provedor: sem credencial, sem corpo.
            _logger.LogWarning(
                "WhatsApp de emergência ({Tipo}) para {Destino} falhou: {Erro}",
                tipo, MascararDestino(destinoE164), ex.Message);
            return ResultadoEnvioWhatsApp.Falhou($"{ex.GetType().Name}: {ex.Message}");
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
