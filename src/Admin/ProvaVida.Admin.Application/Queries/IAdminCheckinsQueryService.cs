using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Application.Queries;

/// <summary>
/// Histórico de check-ins de um usuário no Admin (RF-804). Somente
/// leitura e <b>sem localização</b> (RF-804.3): a coordenada guardada
/// no check-in não sai da consulta. <c>null</c> quando o usuário não
/// existe; página vazia quando existe e nunca fez check-in.
/// </summary>
public interface IAdminCheckinsQueryService
{
    Task<Result<CheckinsUsuarioAdminDto?>> ListarDoUsuarioAsync(
        FiltroCheckinsAdmin filtro);
}
