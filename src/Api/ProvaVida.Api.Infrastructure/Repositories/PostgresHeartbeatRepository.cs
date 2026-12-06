using Dapper;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Infrastructure.Repositories;

/// <summary>
/// Repositório PostgreSQL de heartbeats, implementado via Dapper.
/// </summary>
/// <remarks>
/// As SQLs usam snake_case para corresponder às colunas da tabela <c>heartbeats</c>.
/// O upsert utiliza <c>ON CONFLICT (id) DO UPDATE SET</c> para garantir idempotência.
/// </remarks>
public class PostgresHeartbeatRepository : DapperRepository<Heartbeat>, IHeartbeatRepository
{
    /// <summary>
    /// Inicializa o repositório com a fábrica de conexões PostgreSQL.
    /// </summary>
    /// <param name="factory">Fábrica de conexões PostgreSQL.</param>
    public PostgresHeartbeatRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    /// <inheritdoc/>
    protected override string SelectByIdSql => @"
        SELECT id,
               usuario_id       AS UsuarioId,
               recebido_em      AS RecebidoEm,
               criado_em        AS CriadoEm
        FROM heartbeats
        WHERE id = @Id";

    /// <inheritdoc/>
    protected override string SelectAllSql => @"
        SELECT id,
               usuario_id       AS UsuarioId,
               recebido_em      AS RecebidoEm,
               criado_em        AS CriadoEm
        FROM heartbeats
        ORDER BY recebido_em DESC";

    /// <inheritdoc/>
    protected override string UpsertSql => @"
        INSERT INTO heartbeats (
            id, usuario_id, recebido_em, criado_em
        ) VALUES (
            @Id, @UsuarioId, @RecebidoEm, @CriadoEm
        )
        ON CONFLICT (id) DO UPDATE SET
            recebido_em = EXCLUDED.recebido_em";

    /// <inheritdoc/>
    protected override string DeleteSql => "DELETE FROM heartbeats WHERE id = @Id";

    /// <inheritdoc/>
    public virtual async Task<Result<IEnumerable<Heartbeat>>> GetByUsuarioIdAsync(Guid usuarioId)
    {
        const string sql = @"
            SELECT id,
                   usuario_id       AS UsuarioId,
                   recebido_em      AS RecebidoEm,
                   criado_em        AS CriadoEm
            FROM heartbeats
            WHERE usuario_id = @UsuarioId
            ORDER BY recebido_em DESC";
        try
        {
            using var conn = _factory.Create();
            var items = await conn.QueryAsync<Heartbeat>(sql, new { UsuarioId = usuarioId });
            return Result<IEnumerable<Heartbeat>>.Ok(items);
        }
        catch (Exception ex)
        {
            return Result<IEnumerable<Heartbeat>>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result> AddAsync(Heartbeat heartbeat)
    {
        const string sql = @"
            INSERT INTO heartbeats (
                id, usuario_id, recebido_em, criado_em
            ) VALUES (
                @Id, @UsuarioId, @RecebidoEm, @CriadoEm
            )";
        try
        {
            using var conn = _factory.Create();
            await conn.ExecuteAsync(sql, heartbeat);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }
    }
}
