using Dapper;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Histórico de check-ins de um usuário (RF-804): cabeçalho com último
/// check-in, último heartbeat e atraso pelo critério da Fase 7, mais
/// página mais recentes primeiro com período sobre a data local.
/// <b>Latitude/longitude não são selecionadas</b> (RF-804.3, decisão 4
/// fechada) — a coordenada não sai do banco para o Admin nesta fase.
/// "Hoje" é o dia America/Sao_Paulo.
/// </summary>
public class AdminCheckinsQueryService : IAdminCheckinsQueryService
{
    private const string HojeSp = "(NOW() AT TIME ZONE 'America/Sao_Paulo')::date";

    // Mesmo critério da lista de usuários (8.2) / elegibilidade da
    // Fase 7: sem check-in ontem nem hoje; nunca fez check-in só conta
    // atrasado com a conta tendo 48h ou mais. COALESCE pelo NULL de
    // conta nova sem check-in.
    private const string ExpressaoAtrasado = $"""
        COALESCE(
            (ultimo_checkin.data IS NULL AND u.criado_em <= NOW() - INTERVAL '48 hours')
            OR ultimo_checkin.data < {HojeSp} - 1,
            FALSE)
        """;

    private readonly IDbConnectionFactory _factory;

    public AdminCheckinsQueryService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<Result<CheckinsUsuarioAdminDto?>> ListarDoUsuarioAsync(
        FiltroCheckinsAdmin filtro)
    {
        try
        {
            var f = filtro.Normalizar();
            using var conn = _factory.Create();

            var cabecalho = await conn.QuerySingleOrDefaultAsync<LinhaCabecalho>(
                $"""
                SELECT u.id AS UsuarioId, u.nome AS UsuarioNome,
                       ultimo_checkin.data AS UltimoCheckin,
                       ultimo_heartbeat.recebido_em AS UltimoHeartbeat,
                       {HojeSp} AS Hoje,
                       ({ExpressaoAtrasado}) AS CheckinAtrasado
                FROM usuarios u
                LEFT JOIN LATERAL (
                    SELECT MAX(c.data) AS data FROM checkins c
                    WHERE c.usuario_id = u.id
                ) ultimo_checkin ON TRUE
                LEFT JOIN LATERAL (
                    SELECT MAX(h.recebido_em) AS recebido_em FROM heartbeats h
                    WHERE h.usuario_id = u.id
                ) ultimo_heartbeat ON TRUE
                WHERE u.id = @usuarioId
                """,
                new { usuarioId = f.UsuarioId });

            if (cabecalho is null)
                return Result<CheckinsUsuarioAdminDto?>.Ok(null);

            var (condicoes, parametros) = MontarFiltro(f);

            var total = await conn.ExecuteScalarAsync<int>(
                $"""
                SELECT COUNT(*)::int
                FROM checkins c
                {condicoes}
                """,
                parametros);

            parametros.Add("limite", f.TamanhoPagina);
            parametros.Add("deslocamento", f.Deslocamento);

            // Só data local e chegada ao servidor — sem latitude,
            // longitude, aparelho ou qualquer coordenada (RF-804.3).
            var linhas = await conn.QueryAsync<LinhaCheckin>(
                $"""
                SELECT c.data AS Data, c.criado_em AS CriadoEm
                FROM checkins c
                {condicoes}
                ORDER BY c.data DESC, c.criado_em DESC
                LIMIT @limite OFFSET @deslocamento
                """,
                parametros);

            return Result<CheckinsUsuarioAdminDto?>.Ok(
                new CheckinsUsuarioAdminDto
                {
                    UsuarioId = cabecalho.UsuarioId,
                    UsuarioNome = cabecalho.UsuarioNome,
                    UltimoCheckin = ParaData(cabecalho.UltimoCheckin),
                    UltimoHeartbeat = ParaOffset(cabecalho.UltimoHeartbeat),
                    Hoje = ParaData(cabecalho.Hoje),
                    CheckinAtrasado = cabecalho.CheckinAtrasado,
                    Itens = linhas.Select(l => new CheckinAdminDto
                    {
                        Data = ParaData(l.Data),
                        CriadoEm = ParaOffset(l.CriadoEm),
                    }).ToList(),
                    Total = total,
                    Pagina = f.Pagina,
                    TamanhoPagina = f.TamanhoPagina,
                });
        }
        catch (Exception ex)
        {
            return Result<CheckinsUsuarioAdminDto?>.Fail(ex.Message);
        }
    }

    private static (string Condicoes, DynamicParameters Parametros) MontarFiltro(
        FiltroCheckinsAdmin f)
    {
        // Isolamento por usuário sempre presente; período sobre a data
        // local, extremos inclusivos, cláusulas só com filtro preenchido.
        var clausulas = new List<string> { "c.usuario_id = @usuarioId" };
        var parametros = new DynamicParameters();
        parametros.Add("usuarioId", f.UsuarioId);

        if (f.De.HasValue)
        {
            clausulas.Add("c.data >= @de");
            parametros.Add("de",
                f.De.Value.ToDateTime(TimeOnly.MinValue).Date);
        }

        if (f.Ate.HasValue)
        {
            clausulas.Add("c.data <= @ate");
            parametros.Add("ate",
                f.Ate.Value.ToDateTime(TimeOnly.MinValue).Date);
        }

        return ("WHERE " + string.Join(" AND ", clausulas), parametros);
    }

    // Dapper/Npgsql devolve DATE e TIMESTAMPTZ como DateTime (lição da
    // 7.5/8.2): linhas tipadas com DateTime e conversão explícita.
    private static DateTimeOffset ParaOffset(DateTime valor) =>
        new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    private static DateTimeOffset? ParaOffset(DateTime? valor) =>
        valor is null ? null : ParaOffset(valor.Value);

    private static DateOnly ParaData(DateTime valor) =>
        DateOnly.FromDateTime(valor);

    private static DateOnly? ParaData(DateTime? valor) =>
        valor is null ? null : DateOnly.FromDateTime(valor.Value);

    private sealed class LinhaCabecalho
    {
        public Guid UsuarioId { get; set; }
        public string UsuarioNome { get; set; } = string.Empty;
        public DateTime? UltimoCheckin { get; set; }
        public DateTime? UltimoHeartbeat { get; set; }
        public DateTime Hoje { get; set; }
        public bool CheckinAtrasado { get; set; }
    }

    private sealed class LinhaCheckin
    {
        public DateTime Data { get; set; }
        public DateTime CriadoEm { get; set; }
    }
}
