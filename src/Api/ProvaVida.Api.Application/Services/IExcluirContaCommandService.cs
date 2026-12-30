using ProvaVida.Api.Application.Commands;
using ProvaVida.Shared.Common;

namespace ProvaVida.Api.Application.Services;

/// <summary>
/// Contrato da camada de aplicação para exclusão de conta do usuário.
/// </summary>
/// <remarks>
/// Responsável por orquestrar validação, comparação de senhas, e remoção em cascata
/// de todos os dados do usuário. Nunca lança exceção para fluxos de negócio esperados.
/// </remarks>
public interface IExcluirContaCommandService
{
    /// <summary>
    /// Exclui a conta do usuário autenticado e todos os dados associados.
    /// </summary>
    /// <param name="usuarioId">Identificador único do usuário autenticado.</param>
    /// <param name="command">Dados de confirmação: senha anterior obrigatória.</param>
    /// <returns>
    /// <see cref="Result"/> de sucesso se a exclusão foi concluída;
    /// falha com mensagem explicativa se senha anterior não corresponder ou dados inconsistentes.
    /// </returns>
    /// <remarks>
    /// Fluxo:
    /// 1. Valida comando via FluentValidation
    /// 2. Busca usuário no banco
    /// 3. Compara senha anterior com hash armazenado
    /// 4. Se tudo ok, remove em cascata: tokens, check-ins, notificações, usuário
    /// 5. Retorna resultado de sucesso
    /// A operação é irreversível.
    /// </remarks>
    Task<Result> ExecuteAsync(Guid usuarioId, ExcluirContaCommand command);
}
