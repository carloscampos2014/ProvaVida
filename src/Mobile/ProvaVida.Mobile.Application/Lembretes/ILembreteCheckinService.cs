namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Regras e orquestração dos lembretes locais de check-in (Fase 6).
/// Pontos de chamada (task 6.3): login e logout no AuthMobileService,
/// abertura do app no App.OnStart, check-in no CheckinMobileService, sync
/// pull e conta deletada no SyncService, logoff no LogoffService e exclusão
/// no ExcluirContaMobileService. Tudo best-effort.
/// </summary>
public interface ILembreteCheckinService
{
    /// <summary>
    /// Calcula os próximos alarmes, sem efeito colateral. D é a data do último
    /// check-in; sem check-in, D é o primeiro login; sem nenhum dos dois, D é
    /// hoje. Lembrete diário às 20h de cada dia sem check-in até D+2; lembrete
    /// do segundo dia uma única vez em D+2 às 21h; depois disso, silêncio até
    /// o próximo check-in/login (requirements da Fase 6).
    /// </summary>
    /// <param name="ultimoCheckin">Data local do último check-in, ou <c>null</c> se nunca houve.</param>
    /// <param name="primeiroLogin">Data local do primeiro login neste aparelho, ou <c>null</c>.</param>
    /// <param name="agoraLocal">Instante atual na hora local do aparelho.</param>
    IReadOnlyList<LembreteAgendado> CalcularProximosAlarmes(
        DateOnly? ultimoCheckin,
        DateOnly? primeiroLogin,
        DateTime agoraLocal);

    /// <summary>
    /// Recalcula a partir do último check-in local do usuário, atualiza o
    /// estado salvo e reagenda. Idempotente: chamar várias vezes no mesmo
    /// estado agenda os mesmos alarmes (RF-601.2, RF-607.1). Best-effort:
    /// falha aqui só registra log, nunca bloqueia o fluxo chamador.
    /// </summary>
    Task RecalcularAsync(Guid usuarioId);

    /// <summary>
    /// Cancela todos os lembretes (RF-605). Com <paramref name="apagarEstado"/>
    /// também apaga o estado salvo (exclusão de conta); sem ele, o estado fica
    /// para o próximo login do mesmo usuário (logoff). Best-effort, como o recálculo.
    /// </summary>
    Task CancelarAsync(bool apagarEstado);
}
