using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Services;
using ProvaVida.Shared.Dtos;

namespace ProvaVida.Api.Web.Controllers;

/// <summary>
/// Controller de heartbeat — registra sinal de vida do usuário.
/// </summary>
[ApiController]
[Route("heartbeat")]
[Authorize]
public class HeartbeatController : ControllerBase
{
    private readonly IHeartbeatCommandService _heartbeatService;
    private readonly ILogger<HeartbeatController> _logger;

    /// <summary>
    /// Inicializa o controller com o serviço de heartbeat e o logger.
    /// </summary>
    /// <param name="heartbeatService">Serviço de aplicação para comandos de heartbeat.</param>
    /// <param name="logger">Logger para eventos do controller.</param>
    public HeartbeatController(IHeartbeatCommandService heartbeatService, ILogger<HeartbeatController> logger)
    {
        _heartbeatService = heartbeatService;
        _logger = logger;
    }

    /// <summary>
    /// Registra um novo heartbeat de prova de vida para o usuário autenticado.
    /// </summary>
    /// <param name="request">Dados do heartbeat: usuarioId e horário de recebimento.</param>
    /// <returns>
    /// 200 OK com o heartbeat registrado;
    /// 400 Bad Request para dados inválidos;
    /// 401 Unauthorized se não autenticado;
    /// 404 Not Found se o usuário não for encontrado (conta deletada).
    /// </returns>
    [HttpPost]
    [ProducesResponseType(typeof(HeartbeatResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create([FromBody] HeartbeatRequest request)
    {
        var usuarioIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (usuarioIdClaim is null || !Guid.TryParse(usuarioIdClaim, out var usuarioId))
        {
            _logger.LogWarning("Heartbeat rejeitado: claim NameIdentifier ausente ou inválida.");
            return Unauthorized(new { error = "Token inválido." });
        }

        var command = new EnviarHeartbeatCommand(
            UsuarioId: usuarioId,
            RecebidoEm: request.RecebidoEm
        );

        var result = await _heartbeatService.EnviarAsync(command);

        if (!result.Success)
        {
            _logger.LogWarning("Falha no heartbeat para usuário {UsuarioId}: {Erro}", usuarioId, result.MessageErro);

            if (result.MessageErro?.Contains("não encontrado", StringComparison.OrdinalIgnoreCase) == true)
                return NotFound(new { error = result.MessageErro });

            return BadRequest(new { error = result.MessageErro });
        }

        var response = new HeartbeatResponse(
            Sucesso: true,
            RecebidoEm: request.RecebidoEm
        );

        _logger.LogInformation("Heartbeat registrado para usuário {UsuarioId} em {RecebidoEm}.", usuarioId, request.RecebidoEm);
        return Ok(response);
    }
}
