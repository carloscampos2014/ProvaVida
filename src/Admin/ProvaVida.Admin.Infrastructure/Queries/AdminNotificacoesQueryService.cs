using Dapper;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Histórico de notificações do Admin (RF-803), espelhando a 7.6:
/// cláusulas condicionais só com filtro preenchido, filtro por estado
/// traz o episódio inteiro, mais recentes primeiro com desempate
/// determinístico (tentativas em paralelo nascem no mesmo instante),
/// destino integral não sai da consulta — só a máscara.
/// </summary>
public class AdminNotificacoesQueryService : IAdminNotificacoesQueryService
{
    private readonly IDbConnectionFactory _factory;

    public AdminNotificacoesQueryService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<Result<NotificacoesPaginaDto>> ListarAsync(
        FiltroNotificacoesAdmin filtro)
    {
        try
        {
            var f = filtro.Normalizar();
            var (condicoes, parametros) = MontarFiltro(f);

            using var conn = _factory.Create();

            var total = await conn.ExecuteScalarAsync<int>(
                $"""
                SELECT COUNT(*)::int
                FROM notificacoes_emergencia n
                {condicoes}
                """,
                parametros);

            parametros.Add("limite", f.TamanhoPagina);
            parametros.Add("deslocamento", f.Deslocamento);

            var linhas = await conn.QueryAsync<LinhaNotificacao>(
                $"""
                SELECT n.usuario_id AS UsuarioId,
                       u.nome AS UsuarioNome,
                       n.data_ultimo_checkin AS DataUltimoCheckin,
                       n.tipo AS Tipo, n.canal AS Canal,
                       n.tentativa AS Tentativa, n.destino AS Destino,
                       n.status AS Status,
                       n.janela_expira_em AS JanelaExpiraEm,
                       n.proxima_tentativa_em AS ProximaTentativaEm,
                       n.provedor_id AS ProvedorId, n.erro AS Erro,
                       n.criado_em AS CriadoEm,
                       n.atualizado_em AS AtualizadoEm
                FROM notificacoes_emergencia n
                JOIN usuarios u ON u.id = n.usuario_id
                {condicoes}
                ORDER BY n.criado_em DESC,
                         n.data_ultimo_checkin DESC,
                         n.tipo, n.canal, n.tentativa
                LIMIT @limite OFFSET @deslocamento
                """,
                parametros);

            return Result<NotificacoesPaginaDto>.Ok(new NotificacoesPaginaDto
            {
                Itens = linhas.Select(l => new NotificacaoAdminDto
                {
                    UsuarioId = l.UsuarioId,
                    UsuarioNome = l.UsuarioNome,
                    DataUltimoCheckin = ParaData(l.DataUltimoCheckin),
                    Tipo = l.Tipo,
                    Canal = l.Canal,
                    Tentativa = l.Tentativa,
                    DestinoMascarado = l.Destino is null
                        ? null
                        : MascaraAdmin.Mascarar(l.Destino),
                    Status = l.Status,
                    JanelaExpiraEm = ParaOffset(l.JanelaExpiraEm),
                    ProximaTentativaEm = ParaOffset(l.ProximaTentativaEm),
                    ProvedorId = l.ProvedorId,
                    Erro = l.Erro,
                    CriadoEm = ParaOffset(l.CriadoEm),
                    AtualizadoEm = ParaOffset(l.AtualizadoEm),
                }).ToList(),
                Total = total,
                Pagina = f.Pagina,
                TamanhoPagina = f.TamanhoPagina,
            });
        }
        catch (Exception ex)
        {
            return Result<NotificacoesPaginaDto>.Fail(ex.Message);
        }
    }

    private static (string Condicoes, DynamicParameters Parametros) MontarFiltro(
        FiltroNotificacoesAdmin f)
    {
        var clausulas = new List<string>();
        var parametros = new DynamicParameters();

        if (f.UsuarioId.HasValue)
        {
            clausulas.Add("n.usuario_id = @usuarioId");
            parametros.Add("usuarioId", f.UsuarioId.Value);
        }

        if (f.De.HasValue)
        {
            clausulas.Add("n.criado_em >= @de");
            parametros.Add("de", f.De.Value);
        }

        if (f.Ate.HasValue)
        {
            clausulas.Add("n.criado_em < @ate");
            parametros.Add("ate", f.Ate.Value);
        }

        if (f.DataUltimoCheckin.HasValue)
        {
            clausulas.Add("n.data_ultimo_checkin = @dataUltimoCheckin");
            parametros.Add("dataUltimoCheckin",
                f.DataUltimoCheckin.Value.ToDateTime(TimeOnly.MinValue));
        }

        if (f.Estado is not null)
        {
            // Estado é da linha de estado: traz o episódio inteiro
            // (estado + tentativas), como na 7.6.
            clausulas.Add("""
                EXISTS (
                    SELECT 1 FROM notificacoes_emergencia e
                     WHERE e.usuario_id = n.usuario_id
                       AND e.data_ultimo_checkin = n.data_ultimo_checkin
                       AND e.tipo = 'episodio'
                       AND e.status = @estado)
                """);
            parametros.Add("estado", f.Estado);
        }

        var condicoes = clausulas.Count == 0
            ? string.Empty
            : "WHERE " + string.Join(" AND ", clausulas);
        return (condicoes, parametros);
    }

    // Dapper/Npgsql devolve DATE e TIMESTAMPTZ como DateTime (lição da
    // 7.5/8.2): linhas tipadas com DateTime e conversão explícita.
    private static DateTimeOffset ParaOffset(DateTime valor) =>
        new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    private static DateTimeOffset? ParaOffset(DateTime? valor) =>
        valor is null ? null : ParaOffset(valor.Value);

    private static DateOnly ParaData(DateTime valor) =>
        DateOnly.FromDateTime(valor);

    private sealed class LinhaNotificacao
    {
        public Guid UsuarioId { get; set; }
        public string UsuarioNome { get; set; } = string.Empty;
        public DateTime DataUltimoCheckin { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Canal { get; set; } = string.Empty;
        public int Tentativa { get; set; }
        public string? Destino { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? JanelaExpiraEm { get; set; }
        public DateTime? ProximaTentativaEm { get; set; }
        public string? ProvedorId { get; set; }
        public string? Erro { get; set; }
        public DateTime CriadoEm { get; set; }
        public DateTime AtualizadoEm { get; set; }
    }
}
