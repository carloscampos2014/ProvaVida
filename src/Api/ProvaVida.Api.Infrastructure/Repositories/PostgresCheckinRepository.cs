using Dapper;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Infrastructure.Repositories;

/// <summary>
/// Repositório PostgreSQL de check-ins, implementado via Dapper.
/// </summary>
/// <remarks>
/// As SQLs usam snake_case para corresponder às colunas da tabela <c>checkins</c>.
/// O upsert utiliza <c>ON CONFLICT (id) DO UPDATE SET</c> para garantir idempotência.
/// Registra <see cref="DateOnlyTypeHandler"/> para suporte ao tipo <c>DateOnly</c> no Dapper.
/// </remarks>
public class PostgresCheckinRepository : DapperRepository<Checkin>, ICheckinRepository
{
    /// <summary>
    /// Inicializa o repositório com a fábrica de conexões PostgreSQL.
    /// Registra o type handler de <see cref="System.DateOnly"/> no Dapper.
    /// </summary>
    /// <param name="factory">Fábrica de conexões PostgreSQL.</param>
    public PostgresCheckinRepository(IDbConnectionFactory factory) : base(factory)
    {
        SqlMapper.AddTypeHandler(new DateOnlyTypeHandler());
    }

    /// <inheritdoc/>
    protected override string SelectByIdSql => @"
        SELECT id,
               usuario_id             AS UsuarioId,
               data, latitude, longitude,
               identificacao_aparelho AS IdentificacaoAparelho,
               sincronizado,
               criado_em              AS CriadoEm
        FROM checkins
        WHERE id = @Id";

    /// <inheritdoc/>
    protected override string SelectAllSql => @"
        SELECT id,
               usuario_id             AS UsuarioId,
               data, latitude, longitude,
               identificacao_aparelho AS IdentificacaoAparelho,
               sincronizado,
               criado_em              AS CriadoEm
        FROM checkins
        ORDER BY criado_em DESC";

    /// <inheritdoc/>
    protected override string UpsertSql => @"
        INSERT INTO checkins (
            id, usuario_id, data, latitude, longitude,
            identificacao_aparelho, sincronizado, criado_em
        ) VALUES (
            @Id, @UsuarioId, @Data, @Latitude, @Longitude,
            @IdentificacaoAparelho, @Sincronizado, @CriadoEm
        )
        ON CONFLICT (id) DO UPDATE SET
            latitude               = EXCLUDED.latitude,
            longitude              = EXCLUDED.longitude,
            identificacao_aparelho = EXCLUDED.identificacao_aparelho,
            sincronizado           = EXCLUDED.sincronizado";

    /// <inheritdoc/>
    protected override string DeleteSql => "DELETE FROM checkins WHERE id = @Id";

    /// <inheritdoc/>
    public virtual async Task<Result<IEnumerable<Checkin>>> GetByUsuarioIdAsync(Guid usuarioId)
    {
        const string sql = @"
            SELECT id,
                   usuario_id             AS UsuarioId,
                   data, latitude, longitude,
                   identificacao_aparelho AS IdentificacaoAparelho,
                   sincronizado,
                   criado_em              AS CriadoEm
            FROM checkins
            WHERE usuario_id = @UsuarioId
            ORDER BY data DESC";
        try
        {
            using var conn = _factory.Create();
            var items = await conn.QueryAsync<Checkin>(sql, new { UsuarioId = usuarioId });
            return Result<IEnumerable<Checkin>>.Ok(items);
        }
        catch (Exception ex)
        {
            return Result<IEnumerable<Checkin>>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<Checkin>> GetByUsuarioIdAndDataAsync(Guid usuarioId, DateOnly data)
    {
        const string sql = @"
            SELECT id,
                   usuario_id             AS UsuarioId,
                   data, latitude, longitude,
                   identificacao_aparelho AS IdentificacaoAparelho,
                   sincronizado,
                   criado_em              AS CriadoEm
            FROM checkins
            WHERE usuario_id = @UsuarioId
              AND data = @Data";
        try
        {
            using var conn = _factory.Create();
            var entity = await conn.QueryFirstOrDefaultAsync<Checkin>(sql, new { UsuarioId = usuarioId, Data = data });
            return entity is null
                ? Result<Checkin>.Fail("Check-in não encontrado para a data informada")
                : Result<Checkin>.Ok(entity);
        }
        catch (Exception ex)
        {
            return Result<Checkin>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result<IEnumerable<Checkin>>> GetPendingSyncAsync()
    {
        const string sql = @"
            SELECT id,
                   usuario_id             AS UsuarioId,
                   data, latitude, longitude,
                   identificacao_aparelho AS IdentificacaoAparelho,
                   sincronizado,
                   criado_em              AS CriadoEm
            FROM checkins
            WHERE sincronizado = false
            ORDER BY data DESC";
        try
        {
            using var conn = _factory.Create();
            var items = await conn.QueryAsync<Checkin>(sql);
            return Result<IEnumerable<Checkin>>.Ok(items);
        }
        catch (Exception ex)
        {
            return Result<IEnumerable<Checkin>>.Fail(ex.Message);
        }
    }

    /// <inheritdoc/>
    public virtual async Task<Result> DeleteByUsuarioIdAsync(Guid usuarioId)
    {
        const string sql = "DELETE FROM checkins WHERE usuario_id = @UsuarioId";
        try
        {
            using var conn = _factory.Create();
            await conn.ExecuteAsync(sql, new { UsuarioId = usuarioId });
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }
    }
}
