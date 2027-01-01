using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Application.Queries;

/// <summary>
/// Controle de backup (Fase 8, task 8.6, RF-806): estado da pasta de
/// backups e disparo manual com comando fixo no servidor — nenhuma
/// entrada da tela vira argumento. Sem restore e sem download nesta fase.
/// </summary>
public interface IAdminBackupService
{
    Task<Result<EstadoBackupAdminDto>> ObterEstadoAsync();

    Task<Result<ResultadoBackupAdminDto>> DispararAsync(
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<BackupRecenteAdminDto>>> ListarRecentesAsync(
        int limite = 20);
}
