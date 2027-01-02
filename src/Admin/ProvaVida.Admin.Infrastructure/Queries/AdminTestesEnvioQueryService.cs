using Dapper;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Testes de envio recentes (RF-805.4), lendo <c>testes_envio_admin</c>
/// (V007) direto do banco, como as outras telas do Admin. Destino já nasce
/// mascarado na gravação. Se a tabela ainda não existe (API sem a V007),
/// devolve lista vazia em vez de erro — a tela diz que não há testes.
/// </summary>
public sealed class AdminTestesEnvioQueryService : IAdminTestesEnvioQueryService
{
    private readonly IDbConnectionFactory _factory;

    public AdminTestesEnvioQueryService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TesteEnvioRecenteAdminDto>>>
        ListarRecentesAsync(int limite = 20)
    {
        try
        {
            using var conn = _factory.Create();

            var existe = await conn.ExecuteScalarAsync<string?>(
                "SELECT to_regclass('public.testes_envio_admin')::text");
            if (existe is null)
                return Result<IReadOnlyList<TesteEnvioRecenteAdminDto>>.Ok([]);

            var linhas = await conn.QueryAsync<LinhaTesteEnvio>(
                """
                SELECT canal AS Canal,
                       destino_mascarado AS DestinoMascarado,
                       status AS Status,
                       provedor_id AS ProvedorId,
                       erro AS Erro,
                       criado_em AS CriadoEm
                FROM testes_envio_admin
                ORDER BY criado_em DESC, id DESC
                LIMIT @limite
                """,
                new { limite = Math.Clamp(limite, 1, 100) });

            return Result<IReadOnlyList<TesteEnvioRecenteAdminDto>>.Ok(
                linhas.Select(l => new TesteEnvioRecenteAdminDto
                {
                    Canal = l.Canal,
                    DestinoMascarado = l.DestinoMascarado,
                    Status = l.Status,
                    ProvedorId = l.ProvedorId,
                    Erro = l.Erro,
                    CriadoEm = ParaOffset(l.CriadoEm),
                }).ToList());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<TesteEnvioRecenteAdminDto>>.Fail(ex.Message);
        }
    }

    // TIMESTAMPTZ volta como DateTime (lição 7.5/8.2): conversão explícita.
    private static DateTimeOffset ParaOffset(DateTime valor) =>
        new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    private sealed class LinhaTesteEnvio
    {
        public string Canal { get; init; } = string.Empty;
        public string DestinoMascarado { get; init; } = "***";
        public string Status { get; init; } = string.Empty;
        public string? ProvedorId { get; init; }
        public string? Erro { get; init; }
        public DateTime CriadoEm { get; init; }
    }
}
