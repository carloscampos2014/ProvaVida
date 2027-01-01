using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Configuração do canal de WhatsApp (Twilio), lida das variáveis de
/// ambiente <c>TWILIO_*</c> — padrão da Arquitetura §10 e do restante da API
/// (<c>DB_CONNECTION_STRING</c>, <c>JWT_SECRET</c>, <c>EMAIL_*</c>).
/// Credencial nunca vive no repositório nem em log (RF-708.1). Os templates
/// são os Content SIDs dos templates aprovados pela Meta no Twilio; enquanto
/// conta/template não existirem, alguma variável falta e o canal nasce
/// desativado (RF-708.2).
/// </summary>
/// <param name="AccountSid">Account SID da conta Twilio.</param>
/// <param name="AuthToken">Auth Token da conta Twilio (segredo).</param>
/// <param name="RemetenteE164">Número WhatsApp Business registrado, em E.164.</param>
/// <param name="TemplateAcionamentoContato">Content SID do template de acionamento ao contato.</param>
/// <param name="TemplateAvisoUsuario">Content SID do template do aviso da camada 2 ao usuário.</param>
/// <param name="TemplateRetornoContato">Content SID do template de aviso de retorno ao contato.</param>
/// <param name="TimeoutSegundos">Timeout próprio do envio (design: 30s).</param>
/// <param name="TemplateTeste">
/// Content SID do template de teste do Admin (Fase 8, task 8.5), opcional:
/// sem ele só o teste de WhatsApp fica desativado — os envios de emergência
/// não dependem dele.
/// </param>
public sealed record WhatsAppEmergenciaOptions(
    string AccountSid,
    string AuthToken,
    string RemetenteE164,
    string TemplateAcionamentoContato,
    string TemplateAvisoUsuario,
    string TemplateRetornoContato,
    int TimeoutSegundos = 30,
    string? TemplateTeste = null)
{
    /// <summary>Nomes das variáveis de ambiente exigidas para ativar o canal.</summary>
    public static readonly string[] VariaveisObrigatorias =
    [
        "TWILIO_ACCOUNT_SID",
        "TWILIO_AUTH_TOKEN",
        "TWILIO_WHATSAPP_FROM",
        "TWILIO_WHATSAPP_TEMPLATE_CONTATO",
        "TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO",
        "TWILIO_WHATSAPP_TEMPLATE_RETORNO"
    ];

    /// <summary>
    /// Monta as opções a partir de um leitor de variáveis (ambiente em
    /// produção, dicionário em teste). Devolve <c>null</c> — canal desativado,
    /// RF-708.2 — se qualquer variável obrigatória faltar ou o remetente não
    /// for um telefone brasileiro normalizável; <paramref name="faltantes"/>
    /// lista só os nomes, nunca valores.
    /// </summary>
    public static WhatsAppEmergenciaOptions? TryCreate(
        Func<string, string?> lerVariavel,
        out IReadOnlyList<string> faltantes)
    {
        var valores = new Dictionary<string, string?>();
        var faltando = new List<string>();

        foreach (var nome in VariaveisObrigatorias)
        {
            var valor = lerVariavel(nome);
            valores[nome] = valor;
            if (string.IsNullOrWhiteSpace(valor))
                faltando.Add(nome);
        }

        var remetenteValido = TelefoneE164.TryNormalizar(
            valores["TWILIO_WHATSAPP_FROM"], out var remetenteE164);
        if (!remetenteValido && !faltando.Contains("TWILIO_WHATSAPP_FROM"))
            faltando.Add("TWILIO_WHATSAPP_FROM (valor inválido)");

        faltantes = faltando;
        if (faltando.Count > 0)
            return null;

        return new WhatsAppEmergenciaOptions(
            valores["TWILIO_ACCOUNT_SID"]!.Trim(),
            valores["TWILIO_AUTH_TOKEN"]!.Trim(),
            remetenteE164,
            valores["TWILIO_WHATSAPP_TEMPLATE_CONTATO"]!.Trim(),
            valores["TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO"]!.Trim(),
            valores["TWILIO_WHATSAPP_TEMPLATE_RETORNO"]!.Trim(),
            TemplateTeste: string.IsNullOrWhiteSpace(
                    lerVariavel("TWILIO_WHATSAPP_TEMPLATE_TESTE"))
                ? null
                : lerVariavel("TWILIO_WHATSAPP_TEMPLATE_TESTE")!.Trim());
    }

    /// <summary>Lê as opções do ambiente do processo; <c>null</c> = canal desativado.</summary>
    public static WhatsAppEmergenciaOptions? FromEnvironment(
        out IReadOnlyList<string> faltantes) =>
        TryCreate(Environment.GetEnvironmentVariable, out faltantes);
}
