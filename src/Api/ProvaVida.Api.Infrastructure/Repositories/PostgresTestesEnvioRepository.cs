using Dapper;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Infrastructure.Repositories;

/// <summary>
/// Registro dos testes de envio do Admin (Fase 8, task 8.5, RF-805.4) em
/// <c>testes_envio_admin</c> (V007), via Dapper. Fora da tabela de
/// episódios: teste manual nunca vira episódio nem tentativa de emergência.
/// </summary>
public sealed class PostgresTestesEnvioRepository : ITestesEnvioRepository
{
    private readonly IDbConnectionFactory _factory;

    /// <summary>Inicializa com a fábrica de conexões PostgreSQL.</summary>
    public PostgresTestesEnvioRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <inheritdoc />
    public async Task RegistrarAsync(
        ResultadoTesteEnvio resultado,
        CancellationToken cancellationToken = default)
    {
        using var conn = _factory.Create();
        await conn.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO testes_envio_admin
                    (canal, destino_mascarado, status, provedor_id, erro,
                     criado_em)
                VALUES
                    (@Canal, @DestinoMascarado, @Status, @ProvedorId, @Erro,
                     @CriadoEm)
                """,
                new
                {
                    resultado.Canal,
                    resultado.DestinoMascarado,
                    resultado.Status,
                    resultado.ProvedorId,
                    resultado.Erro,
                    // Npgsql exige offset zero para timestamptz.
                    CriadoEm = resultado.CriadoEm.ToUniversalTime(),
                },
                cancellationToken: cancellationToken));
    }
}
