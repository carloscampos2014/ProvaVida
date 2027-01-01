namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>Resultado possível de uma tentativa de envio de SMS (Fase 7).</summary>
public enum StatusEnvioSms
{
    /// <summary>O provedor (Twilio) aceitou a mensagem.</summary>
    Enviado,

    /// <summary>O envio falhou (provedor, destino inválido ou timeout).</summary>
    Falhou,

    /// <summary>Canal desativado por falta de credencial/remetente; nada foi enviado.</summary>
    Desativado
}

/// <summary>
/// Resultado tipado de uma tentativa de envio de SMS.
/// Falha de provedor é dado, não exceção (design da Fase 7).
/// </summary>
/// <param name="Status">Desfecho da tentativa.</param>
/// <param name="ProvedorId">Id da mensagem no provedor (SID do Twilio), quando houver.</param>
/// <param name="Erro">Motivo da falha, sem segredo, quando houver.</param>
public sealed record ResultadoEnvioSms(
    StatusEnvioSms Status,
    string? ProvedorId,
    string? Erro)
{
    /// <summary>Envio aceito pelo provedor, com o id da mensagem.</summary>
    public static ResultadoEnvioSms Enviado(string provedorId) =>
        new(StatusEnvioSms.Enviado, provedorId, null);

    /// <summary>Envio falhou; <paramref name="erro"/> não contém credencial nem corpo.</summary>
    public static ResultadoEnvioSms Falhou(string erro) =>
        new(StatusEnvioSms.Falhou, null, erro);

    /// <summary>
    /// Canal desativado por falta de configuração; nenhuma rede foi tocada.
    /// <paramref name="faltantes"/> lista só os nomes das variáveis que
    /// faltam (RF-805.3), nunca valores.
    /// </summary>
    public static ResultadoEnvioSms Desativado(IReadOnlyList<string>? faltantes = null) =>
        new(StatusEnvioSms.Desativado, null,
            faltantes is { Count: > 0 }
                ? "Canal de SMS desativado: faltam " +
                  string.Join(", ", faltantes) + "."
                : "Canal de SMS desativado: credencial/remetente não configurado.");
}
