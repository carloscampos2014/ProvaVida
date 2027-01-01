using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Web.Controllers;

/// <summary>
/// Controller de sincronismo — pull e push delta de check-ins entre mobile e API.
/// </summary>
[ApiController]
[Route("sync")]
[Authorize]
public class SyncController : ControllerBase
{
    private const int MaxRegistrosPull = 50;

    private readonly ICheckinRepository _checkinRepository;
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly RetornoEmergenciaTrigger _retornoTrigger;
    private readonly ILogger<SyncController> _logger;

    /// <summary>
    /// Inicializa o controller de sincronismo.
    /// </summary>
    public SyncController(
        ICheckinRepository checkinRepository,
        IUsuarioRepository usuarioRepository,
        RetornoEmergenciaTrigger retornoTrigger,
        ILogger<SyncController> logger)
    {
        _checkinRepository = checkinRepository;
        _usuarioRepository = usuarioRepository;
        _retornoTrigger = retornoTrigger;
        _logger = logger;
    }

    /// <summary>
    /// Pull: busca check-ins do usuário autenticado para sincronização.
    /// Retorna check-ins com data maior que o offset informado, limitados a 50.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Pull([FromQuery] DateTime? offsetData)
    {
        var usuarioIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (usuarioIdClaim is null || !Guid.TryParse(usuarioIdClaim, out var usuarioId))
        {
            return Unauthorized(new { error = "Token inválido." });
        }

        var usuarioExiste = await _usuarioRepository.GetByIdAsync(usuarioId);
        if (!usuarioExiste.Success || usuarioExiste.Data is null)
        {
            _logger.LogWarning("Sync Pull: usuário {UsuarioId} não encontrado (conta deletada).", usuarioId);
            return Ok(new { status = "account-deleted", data = Array.Empty<SyncPullResponse>() });
        }

        var checkinsResult = await _checkinRepository.GetByUsuarioIdAsync(usuarioId);
        if (!checkinsResult.Success || checkinsResult.Data is null)
        {
            return Ok(new { data = Array.Empty<SyncPullResponse>() });
        }

        var dataLimite = offsetData.HasValue && offsetData.Value > DateTime.MinValue
            ? DateOnly.FromDateTime(offsetData.Value)
            : DateOnly.MinValue;

        var items = checkinsResult.Data
            .Where(c => c.Data > dataLimite)
            .OrderBy(c => c.Data)
            .Take(MaxRegistrosPull)
            .Select(c => new SyncPullResponse(
                c.UsuarioId,
                c.Data,
                c.Latitude,
                c.Longitude,
                c.IdentificacaoAparelho))
            .ToList();

        return Ok(new { status = "ok", data = items });
    }

    /// <summary>
    /// Push: recebe um check-in pendente do mobile para persistência no servidor.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(SyncPushResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Push([FromBody] SyncPushRequest request)
    {
        var usuarioIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (usuarioIdClaim is null || !Guid.TryParse(usuarioIdClaim, out var usuarioId))
        {
            return Unauthorized(new { error = "Token inválido." });
        }

        var usuarioExiste = await _usuarioRepository.GetByIdAsync(usuarioId);
        if (!usuarioExiste.Success || usuarioExiste.Data is null)
        {
            _logger.LogWarning("Sync Push: usuário {UsuarioId} não encontrado (conta deletada).", usuarioId);
            return Ok(new { status = "account-deleted" });
        }

        // Verifica se já existe para este dia
        var existente = await _checkinRepository.GetByUsuarioIdAndDataAsync(usuarioId, request.Data);
        if (existente.Success && existente.Data is not null)
        {
            _logger.LogInformation("Sync Push: check-in {Data} já existe no servidor. Idempotente.", request.Data);
            _retornoTrigger.Disparar(usuarioId, request.Data);
            return Ok(new SyncPushResponse(true, request.Data));
        }

        var checkin = new Checkin
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuarioId,
            Data = request.Data,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            IdentificacaoAparelho = request.IdentificacaoAparelho,
            Sincronizado = true,
            CriadoEm = DateTimeOffset.UtcNow
        };

        var resultado = await _checkinRepository.UpsertAsync(checkin);
        if (!resultado.Success)
        {
            _logger.LogError("Sync Push: erro ao persistir check-in {Data} para usuário {UsuarioId}: {Erro}", request.Data, usuarioId, resultado.MessageErro);
            return BadRequest(new { error = resultado.MessageErro });
        }

        _logger.LogInformation("Sync Push: check-in {Data} sincronizado com sucesso para {UsuarioId}.", request.Data, usuarioId);
        _retornoTrigger.Disparar(usuarioId, request.Data);
        return Ok(new SyncPushResponse(true, request.Data));
    }
}
