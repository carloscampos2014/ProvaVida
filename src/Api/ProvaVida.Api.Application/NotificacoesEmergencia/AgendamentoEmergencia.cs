namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Horários da regra reaproveitada do <c>backup-original</c> (Fase 7):
/// detecção diária às 20h50 America/Sao_Paulo (23h50 UTC, o cron do
/// backup), heartbeat de 24h, janela de graça de 6h e 2ª tentativa de
/// ligação 30 min depois da primeira (RF-703.2).
/// </summary>
public static class AgendamentoEmergencia
{
    /// <summary>Hora local (America/Sao_Paulo) da detecção diária.</summary>
    public static readonly TimeOnly HoraDeteccao = new(20, 50);

    /// <summary>Janela de graça da camada 2.</summary>
    public static readonly TimeSpan JanelaGraca = TimeSpan.FromHours(6);

    /// <summary>Heartbeat mais novo que isso suspende o episódio (camada 1).</summary>
    public static readonly TimeSpan IdadeMaximaHeartbeat = TimeSpan.FromHours(24);

    /// <summary>Espaçamento entre as 2 tentativas de ligação.</summary>
    public static readonly TimeSpan EspacamentoLigacao = TimeSpan.FromMinutes(30);

    /// <summary>Teto de cada dormida do worker (não perder evento novo).</summary>
    public static readonly TimeSpan DormidaMaxima = TimeSpan.FromHours(1);

    private static readonly Lazy<TimeZoneInfo> Fuso = new(CarregarFuso);

    /// <summary>Fuso da detecção: America/Sao_Paulo.</summary>
    public static TimeZoneInfo FusoSaoPaulo => Fuso.Value;

    private static TimeZoneInfo CarregarFuso()
    {
        // ID IANA funciona no Linux da VM; o ID do Windows é o fallback
        // para ambiente de teste local (declarado no design).
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
        }
    }

    /// <summary>Data de hoje em America/Sao_Paulo para o instante dado.</summary>
    public static DateOnly DataEmSaoPaulo(DateTimeOffset agora) =>
        DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(agora, FusoSaoPaulo).DateTime);

    /// <summary>Instante da detecção de uma data (20h50 SP), em UTC.</summary>
    public static DateTimeOffset DeteccaoDoDia(DateOnly data)
    {
        var local = data.ToDateTime(HoraDeteccao, DateTimeKind.Unspecified);
        return new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(local, FusoSaoPaulo), TimeSpan.Zero);
    }

    /// <summary>Próxima detecção diária depois de <paramref name="agora"/>.</summary>
    public static DateTimeOffset ProximaDeteccao(DateTimeOffset agora)
    {
        var hoje = DataEmSaoPaulo(agora);
        var deteccaoHoje = DeteccaoDoDia(hoje);
        return deteccaoHoje > agora ? deteccaoHoje : DeteccaoDoDia(hoje.AddDays(1));
    }

    /// <summary>
    /// A detecção está devida? Recuperação (RF-701.6): sem registro
    /// anterior ou com a última detecção antes de ontem, roda já na
    /// subida; se a última foi ontem, espera as 20h50 de hoje; se já
    /// rodou hoje, não repete.
    /// </summary>
    public static bool DeteccaoDevida(DateOnly? ultimaDeteccao, DateTimeOffset agora)
    {
        var hoje = DataEmSaoPaulo(agora);
        if (ultimaDeteccao is null)
            return true;
        if (ultimaDeteccao.Value >= hoje)
            return false;
        if (ultimaDeteccao.Value < hoje.AddDays(-1))
            return true;
        return agora >= DeteccaoDoDia(hoje);
    }

    /// <summary>
    /// Próximo instante em que o worker deve acordar: o menor entre a
    /// próxima detecção, o próximo evento pendente no banco (janela
    /// expirada ou retry de ligação) e o teto de 1h.
    /// </summary>
    public static DateTimeOffset ProximoEvento(
        DateTimeOffset agora, DateTimeOffset? proximoPendente)
    {
        var proximo = ProximaDeteccao(agora);
        if (proximoPendente.HasValue && proximoPendente.Value < proximo)
            proximo = proximoPendente.Value;

        var teto = agora + DormidaMaxima;
        return proximo < teto ? proximo : teto;
    }
}
