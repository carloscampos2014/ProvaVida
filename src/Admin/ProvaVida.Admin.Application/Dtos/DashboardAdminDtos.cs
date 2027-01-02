namespace ProvaVida.Admin.Application.Dtos;

/// <summary>Um ponto de série diária (dia America/Sao_Paulo, valor agregado no banco).</summary>
public sealed record PontoSerieDiaria(DateOnly Dia, int Valor);

/// <summary>Entregas e falhas de um canal nos últimos 7 dias (RF-808.1).</summary>
public sealed class EntregasFalhasCanalDto
{
    public string Canal { get; init; } = string.Empty;
    public int Entregas { get; init; }
    public int Falhas { get; init; }
}

/// <summary>
/// Episódios pelo estado atual (RF-808.1). Leitura declarada: conta o
/// episódio mais recente de cada usuário — episódio antigo já encerrado na
/// prática (usuário voltou) não infla o painel para sempre; cancelado não
/// entra, é estado fechado.
/// </summary>
public sealed class EpisodiosPorEstadoDto
{
    /// <summary>Na janela de graça de 6h (<c>aguardando_resposta</c>).</summary>
    public int AguardandoJanela { get; init; }

    /// <summary>Contato já acionado (<c>disparado</c>).</summary>
    public int Acionados { get; init; }

    /// <summary>Suspensos por heartbeat recente (<c>heartbeat_ativo</c>).</summary>
    public int SuspensosPorHeartbeat { get; init; }
}

/// <summary>Séries diárias de um canal: entregas e falhas por dia (RF-808.2).</summary>
public sealed class SerieCanalDto
{
    public string Canal { get; init; } = string.Empty;
    public IReadOnlyList<PontoSerieDiaria> Entregas { get; init; } = [];
    public IReadOnlyList<PontoSerieDiaria> Falhas { get; init; } = [];
}

/// <summary>
/// Gráficos históricos da Home (RF-808): séries diárias derivadas das
/// tabelas existentes, agregadas no banco, dia vazio = zero, dia
/// America/Sao_Paulo. Acionamentos contam episódio acionado distinto,
/// nunca tentativa (um acionamento gera uma linha por canal).
/// </summary>
public sealed class SeriesHistoricasDto
{
    public int PeriodoDias { get; init; }
    public IReadOnlyList<PontoSerieDiaria> CheckinsPorDia { get; init; } = [];
    public IReadOnlyList<PontoSerieDiaria> NovosUsuariosPorDia { get; init; } = [];
    public IReadOnlyList<PontoSerieDiaria> EpisodiosPorDia { get; init; } = [];
    public IReadOnlyList<PontoSerieDiaria> AcionamentosPorDia { get; init; } = [];
    public IReadOnlyList<SerieCanalDto> EntregasFalhasPorCanal { get; init; } = [];
}
