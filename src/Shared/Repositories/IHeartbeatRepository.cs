using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;

namespace ProvaVida.Shared.Repositories;

/// <summary>
/// Repositório de heartbeats — contrato especializado.
/// </summary>
public interface IHeartbeatRepository : IRepository<Heartbeat>
{
    /// <summary>
    /// Busca heartbeats de um usuário, ordenados por RecebidoEm desc.
    /// </summary>
    /// <param name="usuarioId">Identificador do usuário.</param>
    /// <returns>Resultado com coleção de heartbeats ou falha.</returns>
    Task<Result<IEnumerable<Heartbeat>>> GetByUsuarioIdAsync(Guid usuarioId);

    /// <summary>
    /// Adiciona um novo heartbeat ao repositório.
    /// </summary>
    /// <param name="heartbeat">Heartbeat a ser persistido.</param>
    /// <returns>Resultado da operação.</returns>
    Task<Result> AddAsync(Heartbeat heartbeat);
}
