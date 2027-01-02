using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Web.Controllers;

/// <summary>
/// Configuração do endpoint interno de teste de envio (Fase 8, task 8.5):
/// segredo compartilhado entre Admin e API. <c>ADMIN_TESTE_ENVIO_SEGREDO</c>
/// explícito tem precedência; sem ele, deriva de <c>ADMIN_SENHA</c> (ou do
/// nome antigo <c>Admin__Senha</c>) — credencial que o Carlos já tem nas
/// secrets, sem cadastrar secret nova. A derivação é SHA-256 com prefixo
/// próprio: o header carrega o derivado, nunca a senha do Admin. Sem
/// nenhuma das duas, o endpoint fica fechado (404) — nunca aberto.
/// </summary>
/// <param name="Segredo">Segredo compartilhado; <c>null</c> = fechado.</param>
public sealed record TesteEnvioInternoOptions(string? Segredo)
{
    /// <summary>Nome da variável de ambiente do segredo.</summary>
    public const string VariavelSegredo = "ADMIN_TESTE_ENVIO_SEGREDO";

    /// <summary>Header que carrega o segredo na chamada do Admin.</summary>
    public const string HeaderSegredo = "X-ProvaVida-Admin-Segredo";

    /// <summary>
    /// Monta a partir de um leitor de variáveis: segredo explícito, senão
    /// derivado da senha do Admin, senão <c>null</c> (fechado).
    /// </summary>
    public static TesteEnvioInternoOptions TryCreate(
        Func<string, string?> lerVariavel)
    {
        var explicito = Normalizar(lerVariavel(VariavelSegredo));
        if (explicito is not null)
            return new TesteEnvioInternoOptions(explicito);

        var senhaAdmin = Normalizar(lerVariavel("ADMIN_SENHA"))
                         ?? Normalizar(lerVariavel("Admin__Senha"));
        return new TesteEnvioInternoOptions(
            senhaAdmin is null ? null : Derivar(senhaAdmin));
    }

    /// <summary>Lê do ambiente do processo; sem base = endpoint fechado.</summary>
    public static TesteEnvioInternoOptions FromEnvironment() =>
        TryCreate(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Derivação compartilhada com o Admin (mesma fórmula dos dois lados):
    /// SHA-256 hexadecimal de prefixo próprio + senha do Admin.
    /// </summary>
    public static string Derivar(string senhaAdmin) =>
        Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(
                "provavida-teste-envio:" + senhaAdmin))).ToLowerInvariant();

    internal static string? Normalizar(string? segredo) =>
        string.IsNullOrWhiteSpace(segredo) ? null : segredo.Trim();
}

/// <summary>Pedido de teste de envio vindo do Admin: canal + destino.</summary>
public sealed record TesteEnvioRequest(string? Canal, string? Destino);

/// <summary>
/// Endpoint interno de teste de envio (Fase 8, task 8.5, RF-805): o Admin
/// pede, a API — dona dos canais e das credenciais da Fase 7 — envia o
/// texto de teste fixo e devolve o resultado tipado. É a única mudança na
/// API nesta fase.
///
/// Segurança: sem segredo explícito nem senha do Admin responde 404
/// (fechado, sem anunciar a rota); segredo errado responde 401 com
/// comparação em tempo constante sobre os hashes; o segredo nunca vai para
/// log nem resposta. Não usa JWT de usuário — não é rota do app.
/// </summary>
[ApiController]
[Route("interno/testes-envio")]
public class TesteEnvioInternoController : ControllerBase
{
    private readonly ITesteEnvioService _testeEnvio;
    private readonly TesteEnvioInternoOptions _options;
    private readonly ILogger<TesteEnvioInternoController> _logger;

    public TesteEnvioInternoController(
        ITesteEnvioService testeEnvio,
        TesteEnvioInternoOptions options,
        ILogger<TesteEnvioInternoController> logger)
    {
        _testeEnvio = testeEnvio;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Dispara um teste de canal para o destino informado pelo Admin.
    /// </summary>
    /// <returns>
    /// 200 com o resultado tipado (enviado/falhou/desativado/nao_atendida,
    /// destino mascarado); 400 canal/destino inválido; 401 segredo errado;
    /// 404 endpoint fechado (segredo não configurado).
    /// </returns>
    [HttpPost]
    [ProducesResponseType(typeof(ResultadoTesteEnvio), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Disparar(
        [FromBody] TesteEnvioRequest request,
        CancellationToken cancellationToken)
    {
        if (_options.Segredo is null)
            return NotFound();

        var apresentado = Request.Headers[TesteEnvioInternoOptions.HeaderSegredo]
            .ToString();
        if (!SegredoConfere(apresentado, _options.Segredo))
        {
            // Sem o valor apresentado nem o esperado no log.
            _logger.LogWarning(
                "Teste de envio interno recusado: segredo não confere.");
            return Unauthorized(new { error = "Segredo inválido." });
        }

        try
        {
            var resultado = await _testeEnvio.DispararAsync(
                request.Canal ?? string.Empty,
                request.Destino ?? string.Empty,
                cancellationToken);
            return Ok(resultado);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Comparação em tempo constante: compara os SHA-256 dos dois lados,
    /// então nem o comprimento do segredo vaza pelo tempo de resposta.
    /// </summary>
    public static bool SegredoConfere(string? apresentado, string esperado)
    {
        if (string.IsNullOrEmpty(apresentado))
            return false;
        var hashApresentado = SHA256.HashData(
            Encoding.UTF8.GetBytes(apresentado));
        var hashEsperado = SHA256.HashData(
            Encoding.UTF8.GetBytes(esperado));
        return CryptographicOperations.FixedTimeEquals(
            hashApresentado, hashEsperado);
    }
}
