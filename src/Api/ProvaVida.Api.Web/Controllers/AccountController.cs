using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Services;
using ProvaVida.Shared.Dtos;

namespace ProvaVida.Api.Web.Controllers;

/// <summary>
/// Controller de gerenciamento de conta — alteração de dados e exclusão de conta.
/// </summary>
/// <remarks>
/// Todos os endpoints requerem JWT válido e extraem o ID do usuário do token.
/// </remarks>
[ApiController]
[Route("account")]
[Authorize]
public class AccountController : ControllerBase
{
    private readonly IAlterarContaCommandService _alterarContaService;
    private readonly IExcluirContaCommandService _excluirContaService;
    private readonly ILogger<AccountController> _logger;

    /// <summary>
    /// Inicializa o controller com os serviços de alteração e exclusão de conta.
    /// </summary>
    /// <param name="alterarContaService">Serviço de alteração de conta.</param>
    /// <param name="excluirContaService">Serviço de exclusão de conta.</param>
    /// <param name="logger">Logger para eventos do controller.</param>
    public AccountController(
        IAlterarContaCommandService alterarContaService,
        IExcluirContaCommandService excluirContaService,
        ILogger<AccountController> logger)
    {
        _alterarContaService = alterarContaService;
        _excluirContaService = excluirContaService;
        _logger = logger;
    }

    /// <summary>
    /// Altera os dados da conta do usuário autenticado.
    /// </summary>
    /// <param name="request">Dados novos: nome, WhatsApp, senha anterior, e opcionalmente nova senha.</param>
    /// <returns>
    /// 200 OK com usuário atualizado; 
    /// 400 Bad Request se dados inválidos;
    /// 401 Unauthorized se sessão inválida;
    /// 403 Forbidden se senha anterior incorreta.
    /// </returns>
    [HttpPut]
    [ProducesResponseType(typeof(UsuarioDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> AlterarConta([FromBody] AlterarContaRequest request)
    {
        // Extrai o ID do usuário do JWT
        if (!TryObterUsuarioId(User, out var usuarioId))
        {
            _logger.LogWarning("Falha ao extrair usuário ID do JWT.");
            return Unauthorized(new { error = "Sessão inválida." });
        }

        // Cria o comando e executa
        var command = AlterarContaCommand.FromRequest(
            request.Nome, request.Whatsapp,
            request.ContatoEmergenciaNome, request.ContatoEmergenciaEmail, request.ContatoEmergenciaWhatsapp,
            request.SenhaHashAnterior, request.SenhaHashNova);
        var result = await _alterarContaService.ExecuteAsync(usuarioId, command);

        if (!result.Success)
        {
            _logger.LogWarning("Falha ao alterar conta do usuário {UsuarioId}: {Erro}", usuarioId, result.MessageErro);

            if (result.MessageErro?.Contains("anterior", StringComparison.OrdinalIgnoreCase) == true)
                return StatusCode(StatusCodes.Status403Forbidden, new { error = result.MessageErro });

            return BadRequest(new { error = result.MessageErro });
        }

        var usuario = result.Data!;
        var dto = new UsuarioDto(
            Id: usuario.Id,
            Nome: usuario.Nome,
            Email: usuario.Email,
            Whatsapp: usuario.Whatsapp,
            ContatoEmergenciaNome: usuario.ContatoEmergenciaNome,
            ContatoEmergenciaEmail: usuario.ContatoEmergenciaEmail,
            ContatoEmergenciaWhatsapp: usuario.ContatoEmergenciaWhatsapp,
            CriadoEm: usuario.CriadoEm,
            AtualizadoEm: usuario.AtualizadoEm
        );

        _logger.LogInformation("Conta do usuário {UsuarioId} alterada com sucesso.", usuarioId);
        return Ok(dto);
    }

    /// <summary>
    /// Exclui a conta do usuário autenticado de forma irreversível.
    /// </summary>
    /// <param name="request">Dados de confirmação: senha anterior obrigatória.</param>
    /// <returns>
    /// 204 No Content se exclusão bem-sucedida;
    /// 400 Bad Request se dados inválidos;
    /// 401 Unauthorized se sessão inválida;
    /// 403 Forbidden se senha anterior incorreta.
    /// </returns>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExcluirConta([FromBody] ExcluirContaRequest request)
    {
        // Extrai o ID do usuário do JWT
        if (!TryObterUsuarioId(User, out var usuarioId))
        {
            _logger.LogWarning("Falha ao extrair usuário ID do JWT.");
            return Unauthorized(new { error = "Sessão inválida." });
        }

        // Cria o comando e executa
        var command = ExcluirContaCommand.FromRequest(request.SenhaHashAnterior);
        var result = await _excluirContaService.ExecuteAsync(usuarioId, command);

        if (!result.Success)
        {
            _logger.LogWarning("Falha ao excluir conta do usuário {UsuarioId}: {Erro}", usuarioId, result.MessageErro);

            if (result.MessageErro?.Contains("Senha", StringComparison.OrdinalIgnoreCase) == true)
                return StatusCode(StatusCodes.Status403Forbidden, new { error = result.MessageErro });

            return BadRequest(new { error = result.MessageErro });
        }

        _logger.LogInformation("Conta do usuário {UsuarioId} excluída com sucesso.", usuarioId);
        return NoContent();
    }

    /// <summary>
    /// Extrai o ID do usuário das claims do JWT.
    /// </summary>
    /// <remarks>
    /// O <c>JwtTokenService</c> emite <see cref="ClaimTypes.NameIdentifier"/> e,
    /// com o mapeamento inbound padrão do JwtBearer, é nesse formato que a claim
    /// chega aqui — procurar só por "sub"/"nameid" retornava 401 com token válido.
    /// Os nomes curtos ficam como fallback para tokens emitidos sem o mapeamento.
    /// </remarks>
    private static bool TryObterUsuarioId(ClaimsPrincipal user, out Guid usuarioId)
    {
        var usuarioIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? user.FindFirst("sub")?.Value
            ?? user.FindFirst("nameid")?.Value;
        return Guid.TryParse(usuarioIdClaim, out usuarioId);
    }
}
