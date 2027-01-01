namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>Resultado possível de uma tentativa de envio de WhatsApp (Fase 7).</summary>
public enum StatusEnvioWhatsApp
{
    /// <summary>O provedor (Twilio) aceitou a mensagem.</summary>
    Enviado,

    /// <summary>O envio falhou (provedor, destino inválido ou timeout).</summary>
    Falhou,

    /// <summary>Canal desativado por falta de credencial/template; nada foi enviado.</summary>
    Desativado
}

/// <summary>
/// Resultado tipado de uma tentativa de envio de WhatsApp.
/// Falha de provedor é dado, não exceção (design da Fase 7).
/// </summary>
/// <param name="Status">Desfecho da tentativa.</param>
/// <param name="ProvedorId">Id da mensagem no provedor (SID do Twilio), quando houver.</param>
/// <param name="Erro">Motivo da falha, sem segredo, quando houver.</param>
public sealed record ResultadoEnvioWhatsApp(
    StatusEnvioWhatsApp Status,
    string? ProvedorId,
    string? Erro)
{
    /// <summary>Envio aceito pelo provedor, com o id da mensagem.</summary>
    public static ResultadoEnvioWhatsApp Enviado(string provedorId) =>
        new(StatusEnvioWhatsApp.Enviado, provedorId, null);

    /// <summary>Envio falhou; <paramref name="erro"/> não contém credencial nem corpo.</summary>
    public static ResultadoEnvioWhatsApp Falhou(string erro) =>
        new(StatusEnvioWhatsApp.Falhou, null, erro);

    /// <summary>
    /// Canal desativado por falta de configuração; nenhuma rede foi tocada.
    /// <paramref name="faltantes"/> lista só os nomes das variáveis que
    /// faltam (RF-805.3), nunca valores.
    /// </summary>
    public static ResultadoEnvioWhatsApp Desativado(IReadOnlyList<string>? faltantes = null) =>
        new(StatusEnvioWhatsApp.Desativado, null,
            faltantes is { Count: > 0 }
                ? "Canal de WhatsApp desativado: faltam " +
                  string.Join(", ", faltantes) + "."
                : "Canal de WhatsApp desativado: credencial/template não configurado.");
}
