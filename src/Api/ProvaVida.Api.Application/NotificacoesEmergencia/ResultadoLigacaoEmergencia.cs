namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>Resultado possível de uma tentativa de ligação (Fase 7).</summary>
public enum StatusLigacaoEmergencia
{
    /// <summary>A pessoa atendeu e a mensagem foi lida (TTS, duas vezes).</summary>
    Atendida,

    /// <summary>
    /// Ninguém atendeu: chamou até cair, ocupado, cancelada antes de
    /// atender ou caiu em caixa postal/fax. É o que autoriza a 2ª tentativa
    /// espaçada (RF-703.2) — caixa postal conta como não atendida, mesmo
    /// podendo ter recebido a mensagem gravada.
    /// </summary>
    NaoAtendida,

    /// <summary>Falha do provedor, destino inválido ou timeout.</summary>
    Falhou,

    /// <summary>Canal desativado por falta de credencial/remetente; nada foi ligado.</summary>
    Desativado
}

/// <summary>
/// Resultado tipado de uma tentativa de ligação de emergência.
/// Falha de provedor é dado, não exceção (design da Fase 7). Distingue
/// atendida / não atendida (incl. caixa postal) / falha do provedor,
/// como a task 7.4 pede — quem decide a 2ª tentativa é o worker (7.5).
/// </summary>
/// <param name="Status">Desfecho da tentativa.</param>
/// <param name="ProvedorId">Id da ligação no provedor (SID do Twilio), quando houver.</param>
/// <param name="Erro">
/// Motivo da não-entrega (não atendeu, caixa postal, falha...), sem
/// segredo, quando houver.
/// </param>
/// <param name="DuracaoSegundos">Duração da ligação atendida, quando o provedor informa.</param>
public sealed record ResultadoLigacaoEmergencia(
    StatusLigacaoEmergencia Status,
    string? ProvedorId,
    string? Erro,
    int? DuracaoSegundos)
{
    /// <summary>Ligação atendida pela pessoa; mensagem lida duas vezes.</summary>
    public static ResultadoLigacaoEmergencia Atendida(
        string provedorId, int? duracaoSegundos) =>
        new(StatusLigacaoEmergencia.Atendida, provedorId, null, duracaoSegundos);

    /// <summary>Ninguém atendeu (incl. caixa postal); autoriza a 2ª tentativa.</summary>
    public static ResultadoLigacaoEmergencia NaoAtendida(
        string provedorId, string motivo, int? duracaoSegundos = null) =>
        new(StatusLigacaoEmergencia.NaoAtendida, provedorId, motivo, duracaoSegundos);

    /// <summary>Ligação falhou; <paramref name="erro"/> não contém credencial nem corpo.</summary>
    public static ResultadoLigacaoEmergencia Falhou(string erro) =>
        new(StatusLigacaoEmergencia.Falhou, null, erro, null);

    /// <summary>
    /// Canal desativado por falta de configuração; nenhuma rede foi tocada.
    /// <paramref name="faltantes"/> lista só os nomes das variáveis que
    /// faltam (RF-805.3), nunca valores.
    /// </summary>
    public static ResultadoLigacaoEmergencia Desativado(
        IReadOnlyList<string>? faltantes = null) =>
        new(StatusLigacaoEmergencia.Desativado, null,
            faltantes is { Count: > 0 }
                ? "Canal de ligação desativado: faltam " +
                  string.Join(", ", faltantes) + "."
                : "Canal de ligação desativado: credencial/remetente não configurado.",
            null);
}
