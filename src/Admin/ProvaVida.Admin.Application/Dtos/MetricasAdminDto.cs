namespace ProvaVida.Admin.Application.Dtos;

/// <summary>
/// DTO consolidado com todas as métricas do painel Admin.
/// </summary>
/// <remarks>
/// Todos os valores são calculados diretamente no banco (SQL agregado).
/// <see cref="GeradoEm"/> indica o instante UTC em que as métricas foram coletadas.
/// </remarks>
public class MetricasAdminDto
{
    /// <summary>Total de usuários cadastrados.</summary>
    public int TotalUsuarios { get; init; }

    /// <summary>Usuários criados nos últimos 7 dias.</summary>
    public int NovosUltimos7Dias { get; init; }

    /// <summary>Usuários distintos com check-in registrado hoje (dia America/Sao_Paulo, corrigido na 8.2).</summary>
    public int UsuariosComCheckinHoje { get; init; }

    /// <summary>Usuários sem check-in nos últimos 2 dias (em alerta).</summary>
    public int UsuariosSemCheckin2Dias { get; init; }

    /// <summary>Episódios pelo estado atual (RF-808.1).</summary>
    public EpisodiosPorEstadoDto EpisodiosPorEstado { get; init; } = new();

    /// <summary>Entregas e falhas por canal nos últimos 7 dias (RF-808.1).</summary>
    public IReadOnlyList<EntregasFalhasCanalDto> EntregasFalhas7Dias { get; init; } = [];

    /// <summary>Instante UTC em que as métricas foram geradas.</summary>
    public DateTimeOffset GeradoEm { get; init; } = DateTimeOffset.UtcNow;
}
