namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Estado enxuto do agendamento de lembretes, persistido em Preferences
/// (chaves em <see cref="LembretesCheckinConstantes"/>). É o que o receiver
/// Android lê ao disparar/reiniciar sem depender do contêiner DI nem do SQLite.
/// </summary>
public sealed class EstadoLembretes
{
    /// <summary>Usuário dono dos lembretes; <c>null</c> se nunca houve login neste aparelho.</summary>
    public Guid? UsuarioId { get; set; }

    /// <summary>Data local do último check-in conhecido; <c>null</c> se nunca houve check-in.</summary>
    public DateOnly? UltimoCheckin { get; set; }

    /// <summary>Data local do primeiro login deste usuário neste aparelho.</summary>
    public DateOnly? PrimeiroLogin { get; set; }

    /// <summary>Aviso único de permissão de notificação negada já exibido (RF-606.2).</summary>
    public bool PermissaoAvisada { get; set; }
}
