namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>Um alarme de lembrete a agendar no aparelho.</summary>
/// <param name="Tipo">Tipo do lembrete (diário das 20h ou segundo dia das 21h).</param>
/// <param name="InstanteLocal">Data e hora locais do aparelho em que o lembrete dispara.</param>
public sealed record LembreteAgendado(TipoLembrete Tipo, DateTime InstanteLocal);
