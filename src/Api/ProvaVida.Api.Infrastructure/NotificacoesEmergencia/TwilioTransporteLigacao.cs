using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte de ligação de produção: API HTTP do Twilio (Calls com
/// From/To/Twiml inline — sem hospedar XML) usando o
/// <see cref="HttpClient"/> da BCL — sem o SDK do Twilio, que é
/// dependência pesada para uma VM de 951 MB e para chamadas REST simples.
/// Autenticação Basic com Account SID + Auth Token; nenhum dos dois
/// aparece em log nem em mensagem de erro.
/// </summary>
/// <remarks>
/// <c>MachineDetection=DetectMessageEnd</c>: o provedor espera o fim da
/// saudação (ou o bipe da caixa postal) antes de executar o TwiML — a
/// pessoa ouve a mensagem inteira e a caixa postal grava a mensagem
/// (RF-703.2). É também o que preenche <c>answered_by</c> na consulta da
/// ligação, distinguindo pessoa de caixa postal/fax sem webhook. Se um
/// dia <c>answered_by</c> não vier, ligação <c>completed</c> conta como
/// atendida — o teste real controlado da 7.7 valida esse comportamento.
/// </remarks>
public sealed class TwilioTransporteLigacao : ITransporteLigacao
{
    private readonly LigacaoEmergenciaOptions _options;
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Inicializa o transporte. Único construtor público de propósito: o
    /// registro no DI é por factory explícita no Program.cs, sem
    /// ambiguidade de resolução (lição do LicenseManager, PR #363). O
    /// timeout do <paramref name="httpClient"/> deve ser infinito — quem
    /// impõe o timeout próprio do canal é o serviço, via
    /// CancellationToken.
    /// </summary>
    public TwilioTransporteLigacao(
        LigacaoEmergenciaOptions options,
        HttpClient httpClient)
    {
        _options = options;
        _httpClient = httpClient;
    }

    /// <inheritdoc />
    public async Task<string> IniciarLigacaoAsync(
        string destinoE164,
        string twiml,
        CancellationToken cancellationToken)
    {
        var campos = new Dictionary<string, string>
        {
            ["From"] = _options.RemetenteE164,
            ["To"] = destinoE164,
            ["Twiml"] = twiml,
            ["Timeout"] = _options.TempoToqueSegundos.ToString(
                CultureInfo.InvariantCulture),
            ["MachineDetection"] = "DetectMessageEnd"
        };

        using var resposta = await EnviarAsync(
            HttpMethod.Post,
            $"https://api.twilio.com/2010-04-01/Accounts/{_options.AccountSid}/Calls.json",
            campos,
            cancellationToken);
        var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken);

        if (!resposta.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Twilio recusou a ligação (HTTP {(int)resposta.StatusCode}): " +
                ExtrairErro(corpo));

        using var documento = JsonDocument.Parse(corpo);
        return documento.RootElement.TryGetProperty("sid", out var sid)
               && sid.GetString() is { Length: > 0 } id
            ? id
            : throw new InvalidOperationException(
                "Twilio aceitou a ligação mas não devolveu o id dela.");
    }

    /// <inheritdoc />
    public async Task<EstadoLigacaoProvedor> ConsultarEstadoAsync(
        string provedorId,
        CancellationToken cancellationToken)
    {
        using var resposta = await EnviarAsync(
            HttpMethod.Get,
            $"https://api.twilio.com/2010-04-01/Accounts/{_options.AccountSid}" +
            $"/Calls/{Uri.EscapeDataString(provedorId)}.json",
            campos: null,
            cancellationToken);
        var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken);

        if (!resposta.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Twilio recusou a consulta da ligação " +
                $"(HTTP {(int)resposta.StatusCode}): " + ExtrairErro(corpo));

        using var documento = JsonDocument.Parse(corpo);
        var raiz = documento.RootElement;
        var status = raiz.TryGetProperty("status", out var s)
            ? s.GetString()
            : null;
        var atendidoPor = raiz.TryGetProperty("answered_by", out var a)
            ? a.GetString()
            : null;
        int? duracao = raiz.TryGetProperty("duration", out var d)
                       && int.TryParse(
                           d.GetString(), NumberStyles.Integer,
                           CultureInfo.InvariantCulture, out var segundos)
            ? segundos
            : null;

        return new EstadoLigacaoProvedor(
            status ?? "desconhecido", atendidoPor, duracao);
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod metodo,
        string url,
        Dictionary<string, string>? campos,
        CancellationToken cancellationToken)
    {
        var requisicao = new HttpRequestMessage(metodo, url);
        if (campos is not null)
            requisicao.Content = new FormUrlEncodedContent(campos);
        var credencial = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{_options.AccountSid}:{_options.AuthToken}"));
        requisicao.Headers.Authorization =
            new AuthenticationHeaderValue("Basic", credencial);

        try
        {
            return await _httpClient.SendAsync(requisicao, cancellationToken);
        }
        finally
        {
            requisicao.Dispose();
        }
    }

    private static string ExtrairErro(string corpoResposta)
    {
        try
        {
            using var documento = JsonDocument.Parse(corpoResposta);
            var raiz = documento.RootElement;
            var codigo = raiz.TryGetProperty("code", out var c) ? c.ToString() : "?";
            var mensagem = raiz.TryGetProperty("message", out var m)
                ? m.GetString()
                : null;
            return $"código {codigo}: {mensagem ?? "sem detalhe"}";
        }
        catch (JsonException)
        {
            return "resposta de erro não reconhecida";
        }
    }
}
