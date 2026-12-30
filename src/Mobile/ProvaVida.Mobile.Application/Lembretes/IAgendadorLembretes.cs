namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Agenda os alarmes de lembrete no aparelho. No Android a implementação
/// usa AlarmManager (task 6.2); nas outras plataformas vale a no-op.
/// </summary>
public interface IAgendadorLembretes
{
    /// <summary>
    /// Substitui o conjunto de alarmes pendentes pelos informados: alarmes de
    /// tipos ausentes da lista são cancelados. Recalcular várias vezes com a
    /// mesma lista não duplica alarme (RF-607.1).
    /// </summary>
    Task AgendarAsync(IReadOnlyList<LembreteAgendado> lembretes);

    /// <summary>Cancela todos os alarmes de lembrete pendentes (RF-605).</summary>
    Task CancelarTodosAsync();
}
