using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Configuração do canal de SMS (Twilio), lida das variáveis de ambiente
/// <c>TWILIO_*</c> — padrão da Arquitetura §10 e do restante da API
/// (<c>DB_CONNECTION_STRING</c>, <c>JWT_SECRET</c>, <c>EMAIL_*</c>).
/// Credencial nunca vive no repositório nem em log (RF-708.1).
/// <c>TWILIO_ACCOUNT_SID</c>/<c>TWILIO_AUTH_TOKEN</c> são os mesmos do canal
/// de WhatsApp (7.2); o remetente é próprio do SMS
/// (<c>TWILIO_SMS_FROM</c>, número Twilio habilitado para SMS — não é
/// Messaging Service, como o design pede). Enquanto a conta não existir,
/// alguma variável falta e o canal nasce desativado (RF-708.2).
/// </summary>
/// <param name="AccountSid">Account SID da conta Twilio.</param>
/// <param name="AuthToken">Auth Token da conta Twilio (segredo).</param>
/// <param name="RemetenteE164">Número remetente de SMS, em E.164.</param>
/// <param name="TimeoutSegundos">Timeout próprio do envio (design: 30s).</param>
public sealed record SmsEmergenciaOptions(
    string AccountSid,
    string AuthToken,
    string RemetenteE164,
    int TimeoutSegundos = 30)
{
    /// <summary>Nomes das variáveis de ambiente exigidas para ativar o canal.</summary>
    public static readonly string[] VariaveisObrigatorias =
    [
        "TWILIO_ACCOUNT_SID",
        "TWILIO_AUTH_TOKEN",
        "TWILIO_SMS_FROM"
    ];

    /// <summary>
    /// Monta as opções a partir de um leitor de variáveis (ambiente em
    /// produção, dicionário em teste). Devolve <c>null</c> — canal desativado,
    /// RF-708.2 — se qualquer variável obrigatória faltar ou o remetente não
    /// for um telefone brasileiro normalizável; <paramref name="faltantes"/>
    /// lista só os nomes, nunca valores.
    /// </summary>
    public static SmsEmergenciaOptions? TryCreate(
        Func<string, string?> lerVariavel,
        out IReadOnlyList<string> faltantes)
    {
        var valores = new Dictionary<string, string?>();
        var faltando = new List<string>();

        foreach (var nome in VariaveisObrigatorias)
        {
            var valor = lerVariavel(nome);
            // Nome antigo do /etc/provavida/env da backup-original.
            if (string.IsNullOrWhiteSpace(valor))
            {
                valor = nome switch
                {
                    "TWILIO_ACCOUNT_SID" => lerVariavel("Twilio__AccountSid"),
                    "TWILIO_AUTH_TOKEN" => lerVariavel("Twilio__AuthToken"),
                    _ => lerVariavel("Twilio__FromSms")
                };
            }
            valores[nome] = valor;
            if (string.IsNullOrWhiteSpace(valor))
                faltando.Add(nome);
        }

        var remetenteValido = TelefoneE164.TryNormalizarRemetenteTwilio(
            valores["TWILIO_SMS_FROM"], out var remetenteE164);
        if (!remetenteValido && !faltando.Contains("TWILIO_SMS_FROM"))
            faltando.Add("TWILIO_SMS_FROM (valor inválido)");

        faltantes = faltando;
        if (faltando.Count > 0)
            return null;

        return new SmsEmergenciaOptions(
            valores["TWILIO_ACCOUNT_SID"]!.Trim(),
            valores["TWILIO_AUTH_TOKEN"]!.Trim(),
            remetenteE164);
    }

    /// <summary>Lê as opções do ambiente do processo; <c>null</c> = canal desativado.</summary>
    public static SmsEmergenciaOptions? FromEnvironment(
        out IReadOnlyList<string> faltantes) =>
        TryCreate(Environment.GetEnvironmentVariable, out faltantes);
}
