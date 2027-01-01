namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Máquina de estados dos episódios de emergência (Fase 7, task 7.5),
/// rodando a regra reaproveitada do <c>backup-original</c>: detecção
/// diária 20h50 SP, 48h sem check-in, heartbeat de 24h suspende, aviso
/// ao usuário + janela de graça de 6h, só então o contato é acionado
/// (e-mail + WhatsApp + SMS em paralelo, ligação só se os três
/// falharem). Relógio injetado (<see cref="TimeProvider"/>) para teste.
/// </summary>
public interface IEpisodiosEmergenciaService
{
    /// <summary>
    /// Um ciclo completo do worker: janelas expiradas, retries de
    /// ligação, retornos pendentes e a detecção diária se devida
    /// (incluindo recuperação de detecção perdida, RF-701.6). Falha num
    /// usuário não derruba o ciclo dos outros.
    /// </summary>
    Task ExecutarCicloAsync(CancellationToken cancellationToken = default);

    /// <summary>Detecção diária (camadas 1–2 e repetição RF-704.2).</summary>
    Task ExecutarDeteccaoAsync(CancellationToken cancellationToken = default);

    /// <summary>Expiração das janelas de graça (camada 3 ou cancelamento).</summary>
    Task ExecutarExpiracoesAsync(CancellationToken cancellationToken = default);

    /// <summary>Segundas tentativas de ligação vencidas (RF-703.2).</summary>
    Task ExecutarRetriesLigacaoAsync(CancellationToken cancellationToken = default);

    /// <summary>Avisos de retorno pendentes (RF-705), rede de segurança do gatilho.</summary>
    Task ProcessarRetornosPendentesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso de retorno de um usuário que acabou de fazer check-in/sync
    /// (RF-705): uma vez por episódio, canais que funcionaram,
    /// best-effort — nunca lança para o caminho do check-in.
    /// </summary>
    Task ProcessarRetornoAsync(
        Guid usuarioId,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default);

    /// <summary>Próximo instante em que o worker deve acordar.</summary>
    Task<DateTimeOffset> CalcularProximoEventoAsync(
        CancellationToken cancellationToken = default);
}
