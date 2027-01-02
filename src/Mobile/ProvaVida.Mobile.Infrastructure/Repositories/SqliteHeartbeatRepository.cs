using Dapper;
using ProvaVida.Mobile.Infrastructure.Data;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Infrastructure.Repositories;

/// <summary>
/// Repositório SQLite de heartbeats, implementado via Dapper.
/// </summary>
/// <remarks>
/// As SQLs usam snake_case para corresponder às colunas da tabela <c>heartbeats</c>.
/// O upsert utiliza <c>INSERT OR REPLACE</c> para garantir idempotência no SQLite.
/// O campo <c>id</c> e <c>usuario_id</c> são armazenados como TEXT (representação do <see cref="Guid"/>).
/// O campo <c>recebido_em</c> e <c>criado_em</c> são armazenados como TEXT no formato ISO 8601.
/// Registra <see cref="GuidTypeHandler"/> e <see cref="DateTimeTypeHandler"/> para suporte correto
/// de tipos no Dapper com SQLite.
/// </remarks>
public class SqliteHeartbeatRepository : DapperRepository<Heartbeat>, IHeartbeatRepository
{
    /// <summary>
    /// Inicializa o repositório com a fábrica de conexões SQLite.
    /// Registra os type handlers necessários para Dapper com SQLite.
    /// </summary>
    /// <param name="factory">Fábrica de conexões SQLite.</param>
    public SqliteHeartbeatRepository(IDbConnectionFactory factory) : base(factory)
    {
        SqlMapper.AddTypeHandler(new GuidTypeHandler());
        SqlMapper.AddTypeHandler(new DateTimeTypeHandler());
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
        INSERT OR REPLACE INTO heartbeats (
            id, usuario_id, recebido_em, criado_em
        ) VALUES (
            @Id, @UsuarioId, @RecebidoEm, @CriadoEm
        )";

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
