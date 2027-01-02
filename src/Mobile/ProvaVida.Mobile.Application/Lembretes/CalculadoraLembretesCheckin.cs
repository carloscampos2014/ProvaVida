namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Cálculo puro dos lembretes locais de check-in (Fase 6), sem efeito
/// colateral e sem dependência de plataforma. Fica separado do
/// <see cref="LembreteCheckinService"/> para o receiver Android poder
/// reagendar a partir do estado salvo sem montar o contêiner DI nem abrir
/// o SQLite (design da Fase 6, "Receiver e estado").
/// </summary>
public static class CalculadoraLembretesCheckin
{
    /// <summary>
    /// Calcula os próximos alarmes. D é a data do último check-in; sem
    /// check-in, D é o primeiro login; sem nenhum dos dois, D é hoje.
    /// Lembrete diário às 20h de cada dia sem check-in até D+2; lembrete do
    /// segundo dia uma única vez em D+2 às 21h; depois disso, silêncio até
    /// o próximo check-in/login (requirements da Fase 6).
    /// </summary>
    /// <param name="ultimoCheckin">Data local do último check-in, ou <c>null</c> se nunca houve.</param>
    /// <param name="primeiroLogin">Data local do primeiro login neste aparelho, ou <c>null</c>.</param>
    /// <param name="agoraLocal">Instante atual na hora local do aparelho.</param>
    public static IReadOnlyList<LembreteAgendado> CalcularProximosAlarmes(
        DateOnly? ultimoCheckin,
        DateOnly? primeiroLogin,
        DateTime agoraLocal)
    {
        var hoje = DateOnly.FromDateTime(agoraLocal);
        var d = ultimoCheckin ?? primeiroLogin ?? hoje;

        var alarmes = new List<LembreteAgendado>();

        // Lembrete diário (20h): próximo dia sem check-in, nunca depois de D+2.
        // No dia D houve check-in (ou é o primeiro login), então o primeiro
        // candidato é D+1; se hoje já passou das 20h, o candidato anda um dia.
        var diaDiario = hoje > d ? hoje : d.AddDays(1);
        var instanteDiario = diaDiario.ToDateTime(
            new TimeOnly(LembretesCheckinConstantes.HoraLembreteDiario, 0));
        if (instanteDiario <= agoraLocal)
        {
            diaDiario = diaDiario.AddDays(1);
            instanteDiario = diaDiario.ToDateTime(
                new TimeOnly(LembretesCheckinConstantes.HoraLembreteDiario, 0));
        }

        if (diaDiario <= d.AddDays(2))
            alarmes.Add(new LembreteAgendado(TipoLembrete.Diario, instanteDiario));

        // Lembrete do segundo dia (21h de D+2), uma única vez.
        var instanteSegundoDia = d.AddDays(2).ToDateTime(
            new TimeOnly(LembretesCheckinConstantes.HoraLembreteSegundoDia, 0));
        if (instanteSegundoDia > agoraLocal)
            alarmes.Add(new LembreteAgendado(TipoLembrete.SegundoDia, instanteSegundoDia));

        return alarmes;
    }

    /// <summary>
    /// Decide, no disparo do alarme, se a notificação ainda deve ser exibida
    /// a partir do estado salvo. Protege contra alarme velho: se o usuário
    /// fez check-in depois do agendamento (e o recálculo ainda não rodou),
    /// o lembrete daquele dia não aparece (RF-602.2, RF-603.2).
    /// </summary>
    /// <param name="tipo">Tipo do lembrete que disparou.</param>
    /// <param name="ultimoCheckin">Data local do último check-in conhecido, ou <c>null</c>.</param>
    /// <param name="primeiroLogin">Data local do primeiro login neste aparelho, ou <c>null</c>.</param>
    /// <param name="hoje">Data local de hoje no aparelho.</param>
    public static bool DeveExibir(
        TipoLembrete tipo,
        DateOnly? ultimoCheckin,
        DateOnly? primeiroLogin,
        DateOnly hoje)
    {
        var d = ultimoCheckin ?? primeiroLogin ?? hoje;

        return tipo switch
        {
            // Diário só em dia posterior a D (no dia D houve check-in ou é o
            // primeiro login); depois de D+2 vale o silêncio local.
            TipoLembrete.Diario => hoje > d && hoje <= d.AddDays(2),
            // Segundo dia só a partir de D+2; check-in em D+1/D+2 move o D
            // para frente e esta conta deixa de fechar.
            TipoLembrete.SegundoDia => hoje >= d.AddDays(2),
            _ => false
        };
    }
}
