using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte WhatsApp de produção: API HTTP do Twilio (Messages com
/// ContentSid/ContentVariables quando há template aprovado, ou Body em
/// texto livre — o caminho da backup-original — quando não há)
/// usando o <see cref="HttpClient"/> da BCL — sem o SDK do Twilio, que é
/// dependência pesada para uma VM de 951 MB e para três chamadas REST.
/// Autenticação Basic com Account SID + Auth Token; nenhum dos dois aparece
/// em log nem em mensagem de erro.
/// </summary>
public sealed class TwilioTransporteWhatsApp : ITransporteWhatsApp
{
    private readonly WhatsAppEmergenciaOptions _options;
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Inicializa o transporte. Único construtor público de propósito: o
    /// registro no DI é por factory explícita no Program.cs, sem ambiguidade
    /// de resolução (lição do LicenseManager, PR #363). O timeout do
    /// <paramref name="httpClient"/> deve ser infinito — quem impõe o
    /// timeout próprio do canal é o serviço, via CancellationToken.
    /// </summary>
    public TwilioTransporteWhatsApp(
        WhatsAppEmergenciaOptions options,
        HttpClient httpClient)
    {
        _options = options;
        _httpClient = httpClient;
    }

    /// <inheritdoc />
    public Task<string> EnviarTemplateAsync(
        string destinoE164,
        string templateId,
        IReadOnlyList<string> variaveis,
        CancellationToken cancellationToken)
    {
        var campos = new Dictionary<string, string>
        {
            ["ContentSid"] = templateId
        };
        if (variaveis.Count > 0)
        {
            var posicionais = new Dictionary<string, string>();
            for (var i = 0; i < variaveis.Count; i++)
                posicionais[(i + 1).ToString(CultureInfo.InvariantCulture)] = variaveis[i];
            campos["ContentVariables"] = JsonSerializer.Serialize(posicionais);
        }

        return EnviarAsync(destinoE164, campos, cancellationToken);
    }

    /// <inheritdoc />
    public Task<string> EnviarTextoAsync(
        string destinoE164,
        string texto,
        CancellationToken cancellationToken) =>
        EnviarAsync(
            destinoE164,
            new Dictionary<string, string> { ["Body"] = texto },
            cancellationToken);

    private async Task<string> EnviarAsync(
        string destinoE164,
        Dictionary<string, string> campos,
        CancellationToken cancellationToken)
    {
        campos["From"] = "whatsapp:" + _options.RemetenteE164;
        campos["To"] = "whatsapp:" + destinoE164;

        var url =
            $"https://api.twilio.com/2010-04-01/Accounts/{_options.AccountSid}/Messages.json";
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(campos)
        };
        var credencial = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{_options.AccountSid}:{_options.AuthToken}"));
        requisicao.Headers.Authorization =
            new AuthenticationHeaderValue("Basic", credencial);

        using var resposta = await _httpClient.SendAsync(requisicao, cancellationToken);
        var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken);

        if (!resposta.IsSuccessStatusCode)
        {
            // Só status + código/mensagem do Twilio: sem credencial, sem corpo
            // da nossa mensagem (o corpo da resposta é o erro do provedor).
            throw new InvalidOperationException(
                $"Twilio recusou o envio (HTTP {(int)resposta.StatusCode}): " +
                ExtrairErro(corpo));
        }

        using var documento = JsonDocument.Parse(corpo);
        return documento.RootElement.TryGetProperty("sid", out var sid)
               && sid.GetString() is { Length: > 0 } id
            ? id
            : throw new InvalidOperationException(
                "Twilio aceitou o envio mas não devolveu o id da mensagem.");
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
