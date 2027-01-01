namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>Resultado possível de uma tentativa de envio de e-mail (Fase 7).</summary>
public enum StatusEnvioEmail
{
    /// <summary>O provedor SMTP aceitou a mensagem.</summary>
    Enviado,

    /// <summary>O envio falhou (provedor, destino inválido ou timeout).</summary>
    Falhou,

    /// <summary>Canal desativado por falta de credencial; nada foi enviado.</summary>
    Desativado
}

/// <summary>
/// Resultado tipado de uma tentativa de envio de e-mail.
/// Falha de provedor é dado, não exceção (design da Fase 7).
/// </summary>
/// <param name="Status">Desfecho da tentativa.</param>
/// <param name="ProvedorId">Id da mensagem no provedor, quando houver (SMTP não fornece).</param>
/// <param name="Erro">Motivo da falha, sem segredo, quando houver.</param>
public sealed record ResultadoEnvioEmail(
    StatusEnvioEmail Status,
    string? ProvedorId,
    string? Erro)
{
    /// <summary>Envio aceito pelo provedor.</summary>
    public static ResultadoEnvioEmail Enviado(string? provedorId = null) =>
        new(StatusEnvioEmail.Enviado, provedorId, null);

    /// <summary>Envio falhou; <paramref name="erro"/> não contém credencial nem corpo.</summary>
    public static ResultadoEnvioEmail Falhou(string erro) =>
        new(StatusEnvioEmail.Falhou, null, erro);

    /// <summary>
    /// Canal desativado por falta de configuração; nenhuma rede foi tocada.
    /// <paramref name="faltantes"/> lista só os nomes das variáveis que
    /// faltam (RF-805.3), nunca valores.
    /// </summary>
    public static ResultadoEnvioEmail Desativado(IReadOnlyList<string>? faltantes = null) =>
        new(StatusEnvioEmail.Desativado, null,
            faltantes is { Count: > 0 }
                ? "Canal de e-mail desativado: faltam " +
                  string.Join(", ", faltantes) + "."
                : "Canal de e-mail desativado: credencial não configurada.");
}
