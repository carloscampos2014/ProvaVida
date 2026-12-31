namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>Tipo do lembrete local de check-in (Fase 6).</summary>
public enum TipoLembrete
{
    /// <summary>Lembrete 1: 20h de um dia sem check-in.</summary>
    Diario,

    /// <summary>Lembrete 2: 21h de D+2, segundo dia sem check-in. Único.</summary>
    SegundoDia
}
