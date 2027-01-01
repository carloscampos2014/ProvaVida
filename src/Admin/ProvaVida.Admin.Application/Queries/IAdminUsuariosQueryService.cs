using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Application.Queries;

/// <summary>
/// Consulta de usuários do painel Admin (RF-802): lista paginada mascarada
/// com busca e filtro de check-in atrasado, e detalhe integral.
/// Somente leitura — agir sobre usuário está fora do escopo (decisão 2).
/// </summary>
public interface IAdminUsuariosQueryService
{
    Task<Result<UsuariosPaginaDto>> ListarAsync(FiltroUsuariosAdmin filtro);

    /// <summary>Detalhe integral; <c>Data</c> nulo quando o usuário não existe.</summary>
    Task<Result<UsuarioDetalheAdminDto?>> ObterDetalheAsync(Guid usuarioId);
}
