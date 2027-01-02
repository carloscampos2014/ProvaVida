using Microsoft.Extensions.Logging;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Implementação Twilio do canal de ligação da Fase 7 (task 7.4). Monta o
/// TwiML com o texto aprovado lido duas vezes (RF-706), normaliza o
/// destino para E.164 antes de tocar a rede (reaproveitando
/// <see cref="TelefoneE164"/> da 7.2), disca e espera o desfecho
/// consultando o provedor — é a espera que distingue atendida / não
/// atendida (incl. caixa postal) / falha do provedor. Aplica timeout
/// próprio à tentativa inteira e traduz qualquer falha para
/// <see cref="ResultadoLigacaoEmergencia"/>, sem lançar exceção e sem
/// logar credencial nem corpo (destino sempre mascarado).
/// </summary>
/// <remarks>
/// Fronteira com a 7.5: quando ligar (só se e-mail + WhatsApp + SMS
/// falharam os três) e o agendamento da 2ª tentativa espaçada são do
/// worker de episódios; aqui é uma tentativa só, com seu resultado tipado.
/// </remarks>
public sealed class TwilioLigacaoEmergenciaService : ILigacaoEmergenciaService
{
    private readonly LigacaoEmergenciaOptions _options;
    private readonly ITransporteLigacao _transporte;
    private readonly ILogger<TwilioLigacaoEmergenciaService> _logger;

    /// <summary>
    /// Inicializa o serviço. Único construtor público de propósito: o
    /// registro no DI é por factory explícita no Program.cs, sem
    /// ambiguidade de resolução (lição do LicenseManager, PR #363).
    /// </summary>
    public TwilioLigacaoEmergenciaService(
        LigacaoEmergenciaOptions options,
        ITransporteLigacao transporte,
        ILogger<TwilioLigacaoEmergenciaService> logger)
    {
        _options = options;
        _transporte = transporte;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoLigacaoEmergencia> LigarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default) =>
        LigarAsync(
            destino,
            TemplatesLigacaoEmergencia.TwimlAcionamentoContato(nomeUsuario),
            "emergência",
            cancellationToken);

    /// <inheritdoc />
    public Task<ResultadoLigacaoEmergencia> LigarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        LigarAsync(
            destino,
            TemplatesTesteEnvio.TwimlLigacao(),
            "teste do Admin",
            cancellationToken);

    private async Task<ResultadoLigacaoEmergencia> LigarAsync(
        string destino,
        string twiml,
        string tipo,
        CancellationToken cancellationToken)
    {
        if (!TelefoneE164.TryNormalizar(destino, out var destinoE164))
        {
            _logger.LogWarning(
                "Ligação ({Tipo}) não feita: destino inválido {Destino}.",
                tipo, MascararDestino(destino));
            return ResultadoLigacaoEmergencia.Falhou(
                "Destino de ligação inválido.");
        }

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(_options.TimeoutSegundos));
        using var vinculado = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        try
        {
            var provedorId = await _transporte.IniciarLigacaoAsync(
                destinoE164, twiml, vinculado.Token);

            var resultado = await AguardarDesfechoAsync(
                provedorId, vinculado.Token);

            _logger.LogInformation(
                "Ligação ({Tipo}) para {Destino}: {Status}.",
                tipo, MascararDestino(destinoE164), resultado.Status);
            return resultado;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelamento do chamador não é falha do canal: propaga.
            throw;
        }
        catch (OperationCanceledException)
        {
            // A ligação pode até completar depois; sem desfecho conhecido
            // dentro do timeout, conta como falha — a 2ª tentativa é
            // espaçada (7.5), então não vira ligação dupla em cima da outra.
            _logger.LogWarning(
                "Ligação ({Tipo}) para {Destino} estourou o timeout " +
                "de {Timeout}s aguardando o desfecho.",
                tipo, MascararDestino(destinoE164), _options.TimeoutSegundos);
            return ResultadoLigacaoEmergencia.Falhou(
                $"Timeout de {_options.TimeoutSegundos}s aguardando o " +
                "desfecho da ligação.");
        }
        catch (Exception ex)
        {
            // Só tipo + mensagem do provedor: sem credencial, sem corpo.
            _logger.LogWarning(
                "Ligação ({Tipo}) para {Destino} falhou: {Erro}",
                tipo, MascararDestino(destinoE164), ex.Message);
            return ResultadoLigacaoEmergencia.Falhou(
                $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private async Task<ResultadoLigacaoEmergencia> AguardarDesfechoAsync(
        string provedorId,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var estado = await _transporte.ConsultarEstadoAsync(
                provedorId, cancellationToken);

            switch (estado.Status)
            {
                case "completed":
                    return CaixaPostalOuFax(estado.AtendidoPor)
                        ? ResultadoLigacaoEmergencia.NaoAtendida(
                            provedorId,
                            "Caiu em caixa postal/fax; mensagem pode ter " +
                            "ficado gravada.",
                            estado.DuracaoSegundos)
                        : ResultadoLigacaoEmergencia.Atendida(
                            provedorId, estado.DuracaoSegundos);
                case "no-answer":
                    return ResultadoLigacaoEmergencia.NaoAtendida(
                        provedorId, "Não atendeu.");
                case "busy":
                    return ResultadoLigacaoEmergencia.NaoAtendida(
                        provedorId, "Ocupado.");
                case "canceled":
                    return ResultadoLigacaoEmergencia.NaoAtendida(
                        provedorId, "Ligação cancelada antes de atender.");
                case "failed":
                    return ResultadoLigacaoEmergencia.Falhou(
                        "Provedor reportou falha na ligação.");
                default:
                    // queued/ringing/in-progress (ou status novo do
                    // provedor): ainda não é desfecho, consulta de novo.
                    // Quem limita a espera é o timeout da tentativa.
                    await Task.Delay(
                        TimeSpan.FromSeconds(_options.IntervaloConsultaSegundos),
                        cancellationToken);
                    break;
            }
        }
    }

    private static bool CaixaPostalOuFax(string? atendidoPor) =>
        atendidoPor is not null
        && (atendidoPor.StartsWith("machine", StringComparison.Ordinal)
            || string.Equals(atendidoPor, "fax", StringComparison.Ordinal));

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
