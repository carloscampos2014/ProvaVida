using System.Net.Mail;
using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Implementação SMTP (Gmail) do canal de e-mail da Fase 7 (task 7.1).
/// Monta a mensagem a partir dos templates aprovados (RF-706), valida o
/// destino antes de tocar a rede, aplica timeout próprio e traduz qualquer
/// falha de provedor para <see cref="ResultadoEnvioEmail"/> — sem lançar
/// exceção e sem logar credencial nem corpo (destino sempre mascarado).
/// </summary>
public sealed class GmailSmtpEmailEmergenciaService : IEmailEmergenciaService
{
    private readonly EmailEmergenciaOptions _options;
    private readonly ITransporteEmail _transporte;
    private readonly ILogger<GmailSmtpEmailEmergenciaService> _logger;

    /// <summary>
    /// Inicializa o serviço. Único construtor público de propósito: o registro
    /// no DI é por factory explícita no Program.cs, sem ambiguidade de
    /// resolução (lição do LicenseManager, PR #363).
    /// </summary>
    public GmailSmtpEmailEmergenciaService(
        EmailEmergenciaOptions options,
        ITransporteEmail transporte,
        ILogger<GmailSmtpEmailEmergenciaService> logger)
    {
        _options = options;
        _transporte = transporte;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesEmailEmergencia.AssuntoAcionamentoContato(nomeUsuario),
            TemplatesEmailEmergencia.CorpoAcionamentoContato(nomeUsuario, dataUltimoCheckin),
            "acionamento ao contato",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesEmailEmergencia.AssuntoAvisoUsuario,
            TemplatesEmailEmergencia.CorpoAvisoUsuario(nomeUsuario),
            "aviso ao usuário",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesEmailEmergencia.AssuntoRetornoContato(nomeUsuario),
            TemplatesEmailEmergencia.CorpoRetornoContato(nomeUsuario, dataRetorno),
            "aviso de retorno",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoEnvioEmail> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        EnviarAsync(
            destino,
            TemplatesTesteEnvio.AssuntoEmail,
            TemplatesTesteEnvio.CorpoEmail,
            "teste do Admin",
            cancellationToken);

    private async Task<ResultadoEnvioEmail> EnviarAsync(
        string destino,
        string assunto,
        string corpo,
        string tipo,
        CancellationToken cancellationToken)
    {
        if (!MailAddress.TryCreate(destino, out _))
        {
            _logger.LogWarning(
                "E-mail de emergência ({Tipo}) não enviado: destino inválido {Destino}.",
                tipo, MascararDestino(destino));
            return ResultadoEnvioEmail.Falhou("Destino de e-mail inválido.");
        }

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(_options.TimeoutSegundos));
        using var vinculado = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        try
        {
            await _transporte.EnviarAsync(destino, assunto, corpo, vinculado.Token);
            _logger.LogInformation(
                "E-mail de emergência ({Tipo}) enviado para {Destino}.",
                tipo, MascararDestino(destino));
            // SMTP não devolve id de mensagem do provedor.
            return ResultadoEnvioEmail.Enviado();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelamento do chamador não é falha do canal: propaga.
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning(
                "E-mail de emergência ({Tipo}) para {Destino} estourou o timeout de {Timeout}s.",
                tipo, MascararDestino(destino), _options.TimeoutSegundos);
            return ResultadoEnvioEmail.Falhou(
                $"Timeout de {_options.TimeoutSegundos}s ao enviar e-mail.");
        }
        catch (Exception ex)
        {
            // Só tipo + mensagem do provedor: sem credencial, sem corpo.
            _logger.LogWarning(
                "E-mail de emergência ({Tipo}) para {Destino} falhou: {Erro}",
                tipo, MascararDestino(destino), ex.Message);
            return ResultadoEnvioEmail.Falhou($"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Mascara o destino para log: primeira letra + domínio.</summary>
    internal static string MascararDestino(string destino)
    {
        var arroba = destino.IndexOf('@');
        if (arroba <= 0)
            return "***";
        return $"{destino[0]}***{destino[arroba..]}";
    }
}
