using Dapper;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Implementação do serviço de métricas do painel Admin.
/// </summary>
/// <remarks>
/// Todas as queries executam SQL agregado diretamente no PostgreSQL —
/// nenhum dado bruto é carregado em memória para processamento.
/// </remarks>
public class AdminMetricasQueryService : IAdminMetricasQueryService
{
    private readonly IDbConnectionFactory _factory;

    /// <summary>
    /// Inicializa o serviço com a fábrica de conexões PostgreSQL do Admin.
    /// </summary>
    /// <param name="factory">Fábrica de conexões PostgreSQL.</param>
    public AdminMetricasQueryService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <inheritdoc/>
    public virtual async Task<Result<int>> TotalUsuariosAsync()
    {
        try
        {
            using var conn = _factory.Create();
            var total = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*)::int FROM usuarios");
            return Result<int>.Ok(total);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<int>> NovosUsuariosAsync(int dias)
    {
        try
        {
            using var conn = _factory.Create();
            var total = await conn.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(*)::int
                FROM usuarios
                WHERE criado_em >= NOW() - (@dias || ' days')::INTERVAL
                """,
                new { dias });
            return Result<int>.Ok(total);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<int>> UsuariosComCheckinHojeAsync()
    {
        try
        {
            using var conn = _factory.Create();
            var total = await conn.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(DISTINCT usuario_id)::int
                FROM checkins
                WHERE data = (NOW() AT TIME ZONE 'America/Sao_Paulo')::date
                """);
            return Result<int>.Ok(total);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<int>> UsuariosSemCheckinAsync(int dias)
    {
        try
        {
            using var conn = _factory.Create();
            var total = await conn.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(*)::int
                FROM usuarios u
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM checkins c
                    WHERE c.usuario_id = u.id
                      AND c.data >= (NOW() AT TIME ZONE 'America/Sao_Paulo')::date - (@dias - 1)
                )
                """,
                new { dias });
            return Result<int>.Ok(total);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<MetricasAdminDto>> MetricasAsync()
    {
        try
        {
            var totalTask          = TotalUsuariosAsync();
            var novosTask          = NovosUsuariosAsync(7);
            var checkinHojeTask    = UsuariosComCheckinHojeAsync();
            var semCheckinTask     = UsuariosSemCheckinAsync(2);
            var episodiosTask      = EpisodiosPorEstadoAsync();
            var entregasTask       = EntregasFalhasPorCanal7DiasAsync();

            await Task.WhenAll(totalTask, novosTask, checkinHojeTask, semCheckinTask,
                episodiosTask, entregasTask);

            if (!totalTask.Result.Success)       return Result<MetricasAdminDto>.Fail(totalTask.Result.MessageErro!);
            if (!novosTask.Result.Success)        return Result<MetricasAdminDto>.Fail(novosTask.Result.MessageErro!);
            if (!checkinHojeTask.Result.Success)  return Result<MetricasAdminDto>.Fail(checkinHojeTask.Result.MessageErro!);
            if (!semCheckinTask.Result.Success)   return Result<MetricasAdminDto>.Fail(semCheckinTask.Result.MessageErro!);
            if (!episodiosTask.Result.Success)    return Result<MetricasAdminDto>.Fail(episodiosTask.Result.MessageErro!);
            if (!entregasTask.Result.Success)     return Result<MetricasAdminDto>.Fail(entregasTask.Result.MessageErro!);

            var dto = new MetricasAdminDto
            {
                TotalUsuarios          = totalTask.Result.Data,
                NovosUltimos7Dias      = novosTask.Result.Data,
                UsuariosComCheckinHoje = checkinHojeTask.Result.Data,
                UsuariosSemCheckin2Dias = semCheckinTask.Result.Data,
                EpisodiosPorEstado     = episodiosTask.Result.Data!,
                EntregasFalhas7Dias    = entregasTask.Result.Data!,
                GeradoEm               = DateTimeOffset.UtcNow
            };

            return Result<MetricasAdminDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            return Result<MetricasAdminDto>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<EpisodiosPorEstadoDto>> EpisodiosPorEstadoAsync()
    {
        try
        {
            using var conn = _factory.Create();
            // Estado atual = episódio mais recente de cada usuário (leitura
            // declarada no DTO); cancelado é fechado e não entra.
            var linhas = await conn.QueryAsync<LinhaContagem>(
                """
                SELECT ultimo.status AS Chave, COUNT(*)::int AS Valor
                FROM (
                    SELECT DISTINCT ON (n.usuario_id) n.status
                    FROM notificacoes_emergencia n
                    WHERE n.tipo = 'episodio'
                    ORDER BY n.usuario_id, n.criado_em DESC, n.data_ultimo_checkin DESC
                ) ultimo
                GROUP BY ultimo.status
                """);

            var porStatus = linhas.ToDictionary(l => l.Chave, l => l.Valor);
            return Result<EpisodiosPorEstadoDto>.Ok(new EpisodiosPorEstadoDto
            {
                AguardandoJanela = porStatus.GetValueOrDefault("aguardando_resposta"),
                Acionados = porStatus.GetValueOrDefault("disparado"),
                SuspensosPorHeartbeat = porStatus.GetValueOrDefault("heartbeat_ativo"),
            });
        }
        catch (Exception ex)
        {
            return Result<EpisodiosPorEstadoDto>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<IReadOnlyList<EntregasFalhasCanalDto>>>
        EntregasFalhasPorCanal7DiasAsync()
    {
        try
        {
            using var conn = _factory.Create();
            var linhas = await conn.QueryAsync<LinhaCanal>(
                """
                SELECT canal AS Canal,
                       COUNT(*) FILTER (WHERE status = 'enviado')::int AS Entregas,
                       COUNT(*) FILTER (WHERE status = 'falhou')::int AS Falhas
                FROM notificacoes_emergencia
                WHERE tipo IN ('aviso_usuario', 'acionamento', 'retorno')
                  AND status IN ('enviado', 'falhou')
                  AND criado_em >= NOW() - INTERVAL '7 days'
                GROUP BY canal
                ORDER BY canal
                """);

            IReadOnlyList<EntregasFalhasCanalDto> resultado = linhas
                .Select(l => new EntregasFalhasCanalDto
                {
                    Canal = l.Canal,
                    Entregas = l.Entregas,
                    Falhas = l.Falhas,
                })
                .ToList();
            return Result<IReadOnlyList<EntregasFalhasCanalDto>>.Ok(resultado);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<EntregasFalhasCanalDto>>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<SeriesHistoricasDto>> SeriesHistoricasAsync(int periodoDias)
    {
        try
        {
            var periodo = periodoDias is 7 or 30 or 90 ? periodoDias : 30;
            using var conn = _factory.Create();
            var parametros = new { periodo };

            // generate_series do período + LEFT JOIN: dia vazio vira zero,
            // nunca some do eixo. Dia = America/Sao_Paulo; em checkins a
            // própria data já é a data local do aparelho.
            const string dias = """
                SELECT generate_series(
                    (NOW() AT TIME ZONE 'America/Sao_Paulo')::date - (@periodo - 1),
                    (NOW() AT TIME ZONE 'America/Sao_Paulo')::date,
                    INTERVAL '1 day')::date AS dia
                """;

            var checkins = await conn.QueryAsync<LinhaSerie>(
                $"""
                WITH dias AS ({dias})
                SELECT d.dia AS Dia, COUNT(c.id)::int AS Valor
                FROM dias d
                LEFT JOIN checkins c ON c.data = d.dia
                GROUP BY d.dia ORDER BY d.dia
                """, parametros);

            var novos = await conn.QueryAsync<LinhaSerie>(
                $"""
                WITH dias AS ({dias})
                SELECT d.dia AS Dia, COUNT(u.id)::int AS Valor
                FROM dias d
                LEFT JOIN usuarios u
                  ON (u.criado_em AT TIME ZONE 'America/Sao_Paulo')::date = d.dia
                GROUP BY d.dia ORDER BY d.dia
                """, parametros);

            var episodios = await conn.QueryAsync<LinhaSerie>(
                $"""
                WITH dias AS ({dias})
                SELECT d.dia AS Dia, COUNT(n.id)::int AS Valor
                FROM dias d
                LEFT JOIN notificacoes_emergencia n
                  ON n.tipo = 'episodio'
                 AND (n.criado_em AT TIME ZONE 'America/Sao_Paulo')::date = d.dia
                GROUP BY d.dia ORDER BY d.dia
                """, parametros);

            // Acionamento conta episódio acionado distinto por dia, nunca
            // tentativa: um acionamento gera uma linha por canal.
            var acionamentos = await conn.QueryAsync<LinhaSerie>(
                $"""
                WITH dias AS ({dias}),
                acionados AS (
                    SELECT DISTINCT
                        (criado_em AT TIME ZONE 'America/Sao_Paulo')::date AS dia,
                        usuario_id, data_ultimo_checkin
                    FROM notificacoes_emergencia
                    WHERE tipo = 'acionamento'
                )
                SELECT d.dia AS Dia, COUNT(a.usuario_id)::int AS Valor
                FROM dias d
                LEFT JOIN acionados a ON a.dia = d.dia
                GROUP BY d.dia ORDER BY d.dia
                """, parametros);

            // Canais fixos cruzados com os dias: canal sem tentativa no
            // período também aparece zerado. 'desativado' fora (não é
            // falha do provedor).
            var porCanal = await conn.QueryAsync<LinhaSerieCanal>(
                $"""
                WITH dias AS ({dias}),
                canais AS (
                    SELECT unnest(ARRAY['email', 'whatsapp', 'sms', 'ligacao']) AS canal
                )
                SELECT canais.canal AS Canal, d.dia AS Dia,
                       COUNT(n.id) FILTER (WHERE n.status = 'enviado')::int AS Entregas,
                       COUNT(n.id) FILTER (WHERE n.status = 'falhou')::int AS Falhas
                FROM canais
                CROSS JOIN dias d
                LEFT JOIN notificacoes_emergencia n
                  ON n.canal = canais.canal
                 AND n.tipo IN ('aviso_usuario', 'acionamento', 'retorno')
                 AND n.status IN ('enviado', 'falhou')
                 AND (n.criado_em AT TIME ZONE 'America/Sao_Paulo')::date = d.dia
                GROUP BY canais.canal, d.dia
                ORDER BY canais.canal, d.dia
                """, parametros);

            return Result<SeriesHistoricasDto>.Ok(new SeriesHistoricasDto
            {
                PeriodoDias = periodo,
                CheckinsPorDia = ParaPontos(checkins),
                NovosUsuariosPorDia = ParaPontos(novos),
                EpisodiosPorDia = ParaPontos(episodios),
                AcionamentosPorDia = ParaPontos(acionamentos),
                EntregasFalhasPorCanal = porCanal
                    .GroupBy(l => l.Canal)
                    .Select(g => new SerieCanalDto
                    {
                        Canal = g.Key,
                        Entregas = g.Select(l => new PontoSerieDiaria(
                            DateOnly.FromDateTime(l.Dia), l.Entregas)).ToList(),
                        Falhas = g.Select(l => new PontoSerieDiaria(
                            DateOnly.FromDateTime(l.Dia), l.Falhas)).ToList(),
                    })
                    .ToList(),
            });
        }
        catch (Exception ex)
        {
            return Result<SeriesHistoricasDto>.Fail(ex.Message);
        }
    }

    private static IReadOnlyList<PontoSerieDiaria> ParaPontos(IEnumerable<LinhaSerie> linhas) =>
        linhas.Select(l => new PontoSerieDiaria(DateOnly.FromDateTime(l.Dia), l.Valor)).ToList();

    // Linhas tipadas: Dapper/Npgsql devolve DATE/TIMESTAMPTZ como DateTime
    // (lição da 7.5), nunca record posicional com DateOnly.
    private sealed class LinhaContagem
    {
        public string Chave { get; set; } = string.Empty;
        public int Valor { get; set; }
    }

    private sealed class LinhaCanal
    {
        public string Canal { get; set; } = string.Empty;
        public int Entregas { get; set; }
        public int Falhas { get; set; }
    }

    private sealed class LinhaSerie
    {
        public DateTime Dia { get; set; }
        public int Valor { get; set; }
    }

    private sealed class LinhaSerieCanal
    {
        public string Canal { get; set; } = string.Empty;
        public DateTime Dia { get; set; }
        public int Entregas { get; set; }
        public int Falhas { get; set; }
    }
}
