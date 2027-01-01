using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Application.Queries;

/// <summary>
/// Histórico de notificações de emergência no Admin (RF-803), query
/// própria espelhando a leitura da 7.6 — o Admin não referencia os
/// projetos da API (design 8.3, leitura (a)). Somente leitura: não
/// toca na máquina de estados da 7.5.
/// </summary>
public interface IAdminNotificacoesQueryService
{
    Task<Result<NotificacoesPaginaDto>> ListarAsync(FiltroNotificacoesAdmin filtro);
}
