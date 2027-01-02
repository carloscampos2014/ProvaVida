using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Configuração do canal de WhatsApp (Twilio), lida das variáveis de
/// ambiente <c>TWILIO_*</c> — padrão da Arquitetura §10 e do restante da API
/// (<c>DB_CONNECTION_STRING</c>, <c>JWT_SECRET</c>, <c>EMAIL_*</c>).
/// Credencial nunca vive no repositório nem em log (RF-708.1). Template
/// aprovado pela Meta é <b>opcional</b>: sem Content SID o envio vai em
/// texto livre (<c>Body</c>), como a backup-original sempre fez — é o que
/// funciona com as credenciais que o Carlos já tem, sem cadastrar secret
/// nova. Com template configurado, ele é usado. Os nomes antigos do
/// /etc/provavida/env (<c>Twilio__*</c>) são aceitos como alternativa.
/// </summary>
/// <param name="AccountSid">Account SID da conta Twilio.</param>
/// <param name="AuthToken">Auth Token da conta Twilio (segredo).</param>
/// <param name="RemetenteE164">Número WhatsApp Business registrado, em E.164.</param>
/// <param name="TemplateAcionamentoContato">Content SID opcional; sem ele, texto livre aprovado.</param>
/// <param name="TemplateAvisoUsuario">Content SID opcional; sem ele, texto livre aprovado.</param>
/// <param name="TemplateRetornoContato">Content SID opcional; sem ele, texto livre aprovado.</param>
/// <param name="TimeoutSegundos">Timeout próprio do envio (design: 30s).</param>
/// <param name="TemplateTeste">
/// Content SID opcional do template de teste do Admin (Fase 8, task 8.5):
/// sem ele o teste vai em texto livre, como os demais envios.
/// </param>
public sealed record WhatsAppEmergenciaOptions(
    string AccountSid,
    string AuthToken,
    string RemetenteE164,
    string? TemplateAcionamentoContato,
    string? TemplateAvisoUsuario,
    string? TemplateRetornoContato,
    int TimeoutSegundos = 30,
    string? TemplateTeste = null)
{
    /// <summary>Nomes das variáveis de ambiente exigidas para ativar o canal.</summary>
    public static readonly string[] VariaveisObrigatorias =
    [
        "TWILIO_ACCOUNT_SID",
        "TWILIO_AUTH_TOKEN",
        "TWILIO_WHATSAPP_FROM"
    ];

    // Nomes que a backup-original gravava no /etc/provavida/env.
    private static readonly Dictionary<string, string> NomesAntigos = new()
    {
        ["TWILIO_ACCOUNT_SID"] = "Twilio__AccountSid",
        ["TWILIO_AUTH_TOKEN"] = "Twilio__AuthToken",
        ["TWILIO_WHATSAPP_FROM"] = "Twilio__FromWhatsApp"
    };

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
            if (string.IsNullOrWhiteSpace(valor)
                && NomesAntigos.TryGetValue(nome, out var nomeAntigo))
                valor = lerVariavel(nomeAntigo);
            valores[nome] = valor;
            if (string.IsNullOrWhiteSpace(valor))
                faltando.Add(nome);
        }

        var remetenteValido = TelefoneE164.TryNormalizarRemetenteTwilio(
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
            Opcional(lerVariavel("TWILIO_WHATSAPP_TEMPLATE_CONTATO")),
            Opcional(lerVariavel("TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO")),
            Opcional(lerVariavel("TWILIO_WHATSAPP_TEMPLATE_RETORNO")),
            TemplateTeste: Opcional(
                lerVariavel("TWILIO_WHATSAPP_TEMPLATE_TESTE")));
    }

    private static string? Opcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    /// <summary>Lê as opções do ambiente do processo; <c>null</c> = canal desativado.</summary>
    public static WhatsAppEmergenciaOptions? FromEnvironment(
        out IReadOnlyList<string> faltantes) =>
        TryCreate(Environment.GetEnvironmentVariable, out faltantes);
}
