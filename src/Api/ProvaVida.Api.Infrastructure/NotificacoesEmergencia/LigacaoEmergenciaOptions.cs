using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Configuração do canal de ligação de voz (Twilio), lida das variáveis de
/// ambiente <c>TWILIO_*</c> — padrão da Arquitetura §10 e do restante da
/// API (<c>DB_CONNECTION_STRING</c>, <c>JWT_SECRET</c>, <c>EMAIL_*</c>).
/// Credencial nunca vive no repositório nem em log (RF-708.1).
/// <c>TWILIO_ACCOUNT_SID</c>/<c>TWILIO_AUTH_TOKEN</c> são os mesmos dos
/// canais de WhatsApp (7.2) e SMS (7.3); o remetente é próprio da voz
/// (<c>TWILIO_VOICE_FROM</c>, número Twilio habilitado para ligação).
/// Enquanto a conta não existir, alguma variável falta e o canal nasce
/// desativado (RF-708.2).
/// </summary>
/// <param name="AccountSid">Account SID da conta Twilio.</param>
/// <param name="AuthToken">Auth Token da conta Twilio (segredo).</param>
/// <param name="RemetenteE164">Número remetente de voz, em E.164.</param>
/// <param name="TimeoutSegundos">
/// Timeout próprio da tentativa inteira (discar + esperar o desfecho):
/// toque + leitura da mensagem duas vezes cabem com folga em 180s.
/// </param>
/// <param name="IntervaloConsultaSegundos">
/// De quanto em quanto tempo consultar o desfecho da ligação no provedor.
/// </param>
/// <param name="TempoToqueSegundos">
/// Quanto tempo o telefone do contato toca antes de o provedor desistir
/// (parâmetro Timeout da API de chamadas do Twilio).
/// </param>
public sealed record LigacaoEmergenciaOptions(
    string AccountSid,
    string AuthToken,
    string RemetenteE164,
    int TimeoutSegundos = 180,
    int IntervaloConsultaSegundos = 5,
    int TempoToqueSegundos = 30)
{
    /// <summary>Nomes das variáveis de ambiente exigidas para ativar o canal.</summary>
    public static readonly string[] VariaveisObrigatorias =
    [
        "TWILIO_ACCOUNT_SID",
        "TWILIO_AUTH_TOKEN",
        "TWILIO_VOICE_FROM"
    ];

    /// <summary>
    /// Monta as opções a partir de um leitor de variáveis (ambiente em
    /// produção, dicionário em teste). Devolve <c>null</c> — canal
    /// desativado, RF-708.2 — se qualquer variável obrigatória faltar ou o
    /// remetente não for um telefone brasileiro normalizável;
    /// <paramref name="faltantes"/> lista só os nomes, nunca valores.
    /// </summary>
    public static LigacaoEmergenciaOptions? TryCreate(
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
                    _ => lerVariavel("Twilio__FromVoice")
                };
            }
            valores[nome] = valor;
            if (string.IsNullOrWhiteSpace(valor))
                faltando.Add(nome);
        }

        var remetenteValido = TelefoneE164.TryNormalizarRemetenteTwilio(
            valores["TWILIO_VOICE_FROM"], out var remetenteE164);
        if (!remetenteValido && !faltando.Contains("TWILIO_VOICE_FROM"))
            faltando.Add("TWILIO_VOICE_FROM (valor inválido)");

        faltantes = faltando;
        if (faltando.Count > 0)
            return null;

        return new LigacaoEmergenciaOptions(
            valores["TWILIO_ACCOUNT_SID"]!.Trim(),
            valores["TWILIO_AUTH_TOKEN"]!.Trim(),
            remetenteE164);
    }

    /// <summary>Lê as opções do ambiente do processo; <c>null</c> = canal desativado.</summary>
    public static LigacaoEmergenciaOptions? FromEnvironment(
        out IReadOnlyList<string> faltantes) =>
        TryCreate(Environment.GetEnvironmentVariable, out faltantes);
}
