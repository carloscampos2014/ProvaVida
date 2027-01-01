using Dapper;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Lista e detalhe de usuários do Admin (RF-802), SQL explícito com
/// cláusulas condicionais só com filtro preenchido e LIMIT/OFFSET com
/// teto — a tabela inteira nunca vem para a memória da VM.
/// "Hoje" é o dia America/Sao_Paulo; atrasado segue o critério da Fase 7.
/// </summary>
public class AdminUsuariosQueryService : IAdminUsuariosQueryService
{
    private const string HojeSp = "(NOW() AT TIME ZONE 'America/Sao_Paulo')::date";

    // Critério Fase 7: sem check-in ontem nem hoje; nunca fez check-in só
    // conta atrasado com a conta tendo 48h ou mais (elegibilidade da 7.5).
    // COALESCE: sem check-in e conta nova, a segunda parcela é NULL —
    // sem ele, NULL ordena primeiro no DESC e a lista mente a ordem.
    private const string ExpressaoAtrasado = $"""
        COALESCE(
            (ultimo_checkin.data IS NULL AND u.criado_em <= NOW() - INTERVAL '48 hours')
            OR ultimo_checkin.data < {HojeSp} - 1,
            FALSE)
        """;

    private const string Juncoes = """
        LEFT JOIN LATERAL (
            SELECT MAX(c.data) AS data FROM checkins c WHERE c.usuario_id = u.id
        ) ultimo_checkin ON TRUE
        LEFT JOIN LATERAL (
            SELECT MAX(h.recebido_em) AS recebido_em FROM heartbeats h WHERE h.usuario_id = u.id
        ) ultimo_heartbeat ON TRUE
        LEFT JOIN LATERAL (
            SELECT n.status FROM notificacoes_emergencia n
            WHERE n.usuario_id = u.id AND n.tipo = 'episodio'
            ORDER BY n.criado_em DESC, n.data_ultimo_checkin DESC
            LIMIT 1
        ) episodio ON TRUE
        """;

    private readonly IDbConnectionFactory _factory;

    public AdminUsuariosQueryService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<Result<UsuariosPaginaDto>> ListarAsync(FiltroUsuariosAdmin filtro)
    {
        try
        {
            var f = filtro.Normalizar();
            var (condicoes, parametros) = MontarFiltro(f);

            using var conn = _factory.Create();

            var total = await conn.ExecuteScalarAsync<int>(
                $"""
                SELECT COUNT(*)::int
                FROM usuarios u
                {Juncoes}
                {condicoes}
                """,
                parametros);

            parametros.Add("limite", f.TamanhoPagina);
            parametros.Add("deslocamento", f.Deslocamento);

            var linhas = await conn.QueryAsync<LinhaUsuario>(
                $"""
                SELECT u.id AS Id, u.nome AS Nome, u.email AS Email,
                       u.criado_em AS CriadoEm,
                       ultimo_checkin.data AS UltimoCheckin,
                       ultimo_heartbeat.recebido_em AS UltimoHeartbeat,
                       episodio.status AS EstadoEpisodio,
                       ({ExpressaoAtrasado}) AS CheckinAtrasado
                FROM usuarios u
                {Juncoes}
                {condicoes}
                ORDER BY ({ExpressaoAtrasado}) DESC, u.nome, u.id
                LIMIT @limite OFFSET @deslocamento
                """,
                parametros);

            return Result<UsuariosPaginaDto>.Ok(new UsuariosPaginaDto
            {
                Itens = linhas.Select(l => new UsuarioAdminDto
                {
                    Id = l.Id,
                    Nome = l.Nome,
                    EmailMascarado = MascaraAdmin.Mascarar(l.Email),
                    CriadoEm = ParaOffset(l.CriadoEm),
                    UltimoCheckin = ParaData(l.UltimoCheckin),
                    UltimoHeartbeat = ParaOffset(l.UltimoHeartbeat),
                    EstadoEpisodio = l.EstadoEpisodio,
                    CheckinAtrasado = l.CheckinAtrasado,
                }).ToList(),
                Total = total,
                Pagina = f.Pagina,
                TamanhoPagina = f.TamanhoPagina,
            });
        }
        catch (Exception ex)
        {
            return Result<UsuariosPaginaDto>.Fail(ex.Message);
        }
    }

    public async Task<Result<UsuarioDetalheAdminDto?>> ObterDetalheAsync(Guid usuarioId)
    {
        try
        {
            using var conn = _factory.Create();
            var linha = await conn.QuerySingleOrDefaultAsync<LinhaDetalhe>(
                $"""
                SELECT u.id AS Id, u.nome AS Nome, u.email AS Email,
                       u.whatsapp AS Whatsapp,
                       u.contato_emergencia_nome AS ContatoEmergenciaNome,
                       u.contato_emergencia_email AS ContatoEmergenciaEmail,
                       u.contato_emergencia_whatsapp AS ContatoEmergenciaWhatsapp,
                       u.criado_em AS CriadoEm,
                       ultimo_checkin.data AS UltimoCheckin,
                       ultimo_heartbeat.recebido_em AS UltimoHeartbeat,
                       episodio.status AS EstadoEpisodio,
                       ({ExpressaoAtrasado}) AS CheckinAtrasado
                FROM usuarios u
                {Juncoes}
                WHERE u.id = @usuarioId
                """,
                new { usuarioId });

            if (linha is null)
                return Result<UsuarioDetalheAdminDto?>.Ok(null);

            return Result<UsuarioDetalheAdminDto?>.Ok(new UsuarioDetalheAdminDto
            {
                Id = linha.Id,
                Nome = linha.Nome,
                Email = linha.Email,
                Whatsapp = linha.Whatsapp,
                ContatoEmergenciaNome = linha.ContatoEmergenciaNome,
                ContatoEmergenciaEmail = linha.ContatoEmergenciaEmail,
                ContatoEmergenciaWhatsapp = linha.ContatoEmergenciaWhatsapp,
                CriadoEm = ParaOffset(linha.CriadoEm),
                UltimoCheckin = ParaData(linha.UltimoCheckin),
                UltimoHeartbeat = ParaOffset(linha.UltimoHeartbeat),
                EstadoEpisodio = linha.EstadoEpisodio,
                CheckinAtrasado = linha.CheckinAtrasado,
            });
        }
        catch (Exception ex)
        {
            return Result<UsuarioDetalheAdminDto?>.Fail(ex.Message);
        }
    }

    private static (string Condicoes, DynamicParameters Parametros) MontarFiltro(
        FiltroUsuariosAdmin f)
    {
        var clausulas = new List<string>();
        var parametros = new DynamicParameters();

        if (f.Busca is not null)
        {
            // Busca nunca concatenada; curingas do LIKE escapados para a
            // busca ser literal.
            clausulas.Add("(u.nome ILIKE @busca ESCAPE '\\' OR u.email ILIKE @busca ESCAPE '\\')");
            parametros.Add("busca", $"%{EscaparLike(f.Busca)}%");
        }

        if (f.SomenteAtrasados)
            clausulas.Add($"({ExpressaoAtrasado})");

        var condicoes = clausulas.Count == 0
            ? string.Empty
            : "WHERE " + string.Join(" AND ", clausulas);
        return (condicoes, parametros);
    }

    private static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    // Dapper/Npgsql devolve DATE e TIMESTAMPTZ como DateTime (lição da 7.5):
    // linhas tipadas com DateTime e conversão explícita aqui.
    private static DateTimeOffset ParaOffset(DateTime valor) =>
        new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    private static DateTimeOffset? ParaOffset(DateTime? valor) =>
        valor is null ? null : ParaOffset(valor.Value);

    private static DateOnly? ParaData(DateTime? valor) =>
        valor is null ? null : DateOnly.FromDateTime(valor.Value);

    private sealed class LinhaUsuario
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public DateTime CriadoEm { get; set; }
        public DateTime? UltimoCheckin { get; set; }
        public DateTime? UltimoHeartbeat { get; set; }
        public string? EstadoEpisodio { get; set; }
        public bool CheckinAtrasado { get; set; }
    }

    private sealed class LinhaDetalhe
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Whatsapp { get; set; } = string.Empty;
        public string ContatoEmergenciaNome { get; set; } = string.Empty;
        public string ContatoEmergenciaEmail { get; set; } = string.Empty;
        public string ContatoEmergenciaWhatsapp { get; set; } = string.Empty;
        public DateTime CriadoEm { get; set; }
        public DateTime? UltimoCheckin { get; set; }
        public DateTime? UltimoHeartbeat { get; set; }
        public string? EstadoEpisodio { get; set; }
        public bool CheckinAtrasado { get; set; }
    }
}
