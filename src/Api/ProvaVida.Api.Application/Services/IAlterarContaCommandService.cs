using ProvaVida.Api.Application.Commands;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;

namespace ProvaVida.Api.Application.Services;

/// <summary>
/// Contrato da camada de aplicação para alteração de dados de conta do usuário.
/// </summary>
/// <remarks>
/// Responsável por orquestrar validação, comparação de senhas, atualização no banco
/// e revogação de tokens. Nunca lança exceção para fluxos de negócio esperados.
/// </remarks>
public interface IAlterarContaCommandService
{
    /// <summary>
    /// Altera os dados de conta do usuário autenticado.
    /// </summary>
    /// <param name="usuarioId">Identificador único do usuário autenticado.</param>
    /// <param name="command">Dados novos: nome, WhatsApp, e senhas anterior e nova (opcional).</param>
    /// <returns>
    /// <see cref="Result{Usuario}"/> com o usuário atualizado se bem-sucedido;
    /// falha com mensagem explicativa se dados inválidos ou senha anterior não corresponder.
    /// </returns>
    /// <remarks>
    /// Fluxo:
    /// 1. Valida comando via FluentValidation
    /// 2. Busca usuário no banco
    /// 3. Compara senha anterior com hash armazenado
    /// 4. Se tudo ok, atualiza nome/WhatsApp/senha e revoga todos os refresh tokens deste usuário
    /// 5. Retorna usuário atualizado
    /// </remarks>
    Task<Result<Usuario>> ExecuteAsync(Guid usuarioId, AlterarContaCommand command);
}
