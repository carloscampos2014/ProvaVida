using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Application.Queries;

/// <summary>
/// Cliente do endpoint interno de teste de envio da API (Fase 8, task 8.5):
/// o Admin só dispara e mostra o resultado — canais e credenciais da
/// Fase 7 continuam na API. Sem segredo/URL configurados, devolve resultado
/// desativado nomeando as variáveis que faltam, sem tocar a rede.
/// </summary>
public interface IAdminTesteEnvioClient
{
    Task<Result<ResultadoTesteEnvioAdminDto>> DispararAsync(
        string canal,
        string destino,
        CancellationToken cancellationToken = default);
}

/// <summary>Testes de envio recentes registrados (RF-805.4), só leitura.</summary>
public interface IAdminTestesEnvioQueryService
{
    Task<Result<IReadOnlyList<TesteEnvioRecenteAdminDto>>> ListarRecentesAsync(
        int limite = 20);
}
