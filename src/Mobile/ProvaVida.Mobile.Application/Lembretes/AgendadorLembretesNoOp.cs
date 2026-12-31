namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Implementação vazia de <see cref="IAgendadorLembretes"/> para plataformas
/// não-Android (no Android vale a implementação com AlarmManager da task
/// 6.2). Não agenda nada; o restante do app funciona igual.
/// </summary>
public sealed class AgendadorLembretesNoOp : IAgendadorLembretes
{
    /// <inheritdoc/>
    public Task AgendarAsync(IReadOnlyList<LembreteAgendado> lembretes) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task CancelarTodosAsync() => Task.CompletedTask;
}
