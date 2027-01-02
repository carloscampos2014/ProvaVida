using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Configuração do cliente do endpoint interno de teste de envio (Fase 8,
/// task 8.5), lida das variáveis de ambiente: <c>PROVAVIDA_API_URL</c>
/// (endereço interno da API na VM) e o segredo compartilhado:
/// <c>ADMIN_TESTE_ENVIO_SEGREDO</c> explícito ou, sem ele, derivado de
/// <c>ADMIN_SENHA</c>/<c>Admin__Senha</c> com a mesma fórmula da API —
/// nenhuma secret nova. Segredo nunca vive no repo nem em log.
/// </summary>
/// <param name="ApiUrl">Base da API; <c>null</c> = não configurada.</param>
/// <param name="Segredo">Segredo compartilhado; <c>null</c> = não configurado.</param>
public sealed record AdminTesteEnvioOptions(string? ApiUrl, string? Segredo)
{
    public const string VariavelApiUrl = "PROVAVIDA_API_URL";
    public const string VariavelSegredo = "ADMIN_TESTE_ENVIO_SEGREDO";
    public const string HeaderSegredo = "X-ProvaVida-Admin-Segredo";

    /// <summary>Nomes das variáveis que faltam (nunca valores).</summary>
    public IReadOnlyList<string> Faltantes
    {
        get
        {
            var faltantes = new List<string>();
            if (string.IsNullOrWhiteSpace(ApiUrl))
                faltantes.Add(VariavelApiUrl);
            if (string.IsNullOrWhiteSpace(Segredo))
                faltantes.Add(VariavelSegredo);
            return faltantes;
        }
    }

    /// <summary>
    /// Monta a partir de um leitor de variáveis: URL (padrão localhost da
    /// VM quando ausente) e segredo explícito ou derivado da senha do Admin.
    /// </summary>
    public static AdminTesteEnvioOptions TryCreate(
        Func<string, string?> lerVariavel)
    {
        var segredo = Normalizar(lerVariavel(VariavelSegredo));
        if (segredo is null)
        {
            var senhaAdmin = Normalizar(lerVariavel("ADMIN_SENHA"))
                             ?? Normalizar(lerVariavel("Admin__Senha"));
            segredo = senhaAdmin is null ? null : Derivar(senhaAdmin);
        }

        return new AdminTesteEnvioOptions(
            Normalizar(lerVariavel(VariavelApiUrl)) ?? "http://localhost:5001",
            segredo);
    }

    /// <summary>Lê as opções do ambiente do processo.</summary>
    public static AdminTesteEnvioOptions FromEnvironment() =>
        TryCreate(Environment.GetEnvironmentVariable);

    /// <summary>Mesma derivação da API: SHA-256 de prefixo + senha.</summary>
    public static string Derivar(string senhaAdmin) =>
        Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(
                "provavida-teste-envio:" + senhaAdmin))).ToLowerInvariant();

    internal static string? Normalizar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}

/// <summary>
/// Cliente HTTP do endpoint interno <c>POST /interno/testes-envio</c> da API
/// (design 8.5b): manda canal + destino com o segredo no header e devolve o
/// resultado tipado como veio, sem inventar sucesso. Sem configuração,
/// devolve desativado nomeando as variáveis que faltam (RF-805.3) sem tocar
/// a rede. Timeout generoso porque a ligação de teste espera o desfecho
/// (timeout próprio do canal é 180s).
/// </summary>
public sealed class AdminTesteEnvioClient : IAdminTesteEnvioClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;
    private readonly AdminTesteEnvioOptions _options;

    public AdminTesteEnvioClient(HttpClient http, AdminTesteEnvioOptions options)
    {
        _http = http;
        _options = options;
    }

    /// <inheritdoc />
    public async Task<Result<ResultadoTesteEnvioAdminDto>> DispararAsync(
        string canal,
        string destino,
        CancellationToken cancellationToken = default)
    {
        if (_options.Faltantes.Count > 0)
        {
            return Result<ResultadoTesteEnvioAdminDto>.Ok(
                new ResultadoTesteEnvioAdminDto
                {
                    Canal = canal,
                    Status = "desativado",
                    DestinoMascarado = MascaraAdmin.Mascarar(destino),
                    Erro = "Teste de envio desativado no Admin: faltam " +
                           string.Join(", ", _options.Faltantes) + ".",
                    CriadoEm = DateTimeOffset.UtcNow,
                });
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_options.ApiUrl!.TrimEnd('/')}/interno/testes-envio")
            {
                Content = JsonContent.Create(new { canal, destino }),
            };
            request.Headers.Add(
                AdminTesteEnvioOptions.HeaderSegredo, _options.Segredo);

            using var response = await _http.SendAsync(
                request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // 404 = endpoint fechado na API (segredo não configurado lá);
                // 401 = segredos diferentes. Sem corpo/segredo na mensagem.
                var motivo = (int)response.StatusCode switch
                {
                    404 => "Endpoint de teste fechado na API: confira " +
                           "ADMIN_SENHA (ou " +
                           AdminTesteEnvioOptions.VariavelSegredo +
                           ") na API.",
                    401 => "A API recusou o segredo: confira se ADMIN_SENHA " +
                           "(ou " + AdminTesteEnvioOptions.VariavelSegredo +
                           ") é o mesmo no Admin e na API.",
                    400 => "A API recusou canal/destino inválido.",
                    var codigo => $"A API respondeu HTTP {codigo}.",
                };
                return Result<ResultadoTesteEnvioAdminDto>.Fail(motivo);
            }

            var resultado = await response.Content
                .ReadFromJsonAsync<ResultadoTesteEnvioAdminDto>(
                    JsonOptions, cancellationToken);
            return resultado is null
                ? Result<ResultadoTesteEnvioAdminDto>.Fail(
                    "A API devolveu resposta vazia.")
                : Result<ResultadoTesteEnvioAdminDto>.Ok(resultado);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Só tipo + mensagem; sem segredo nem destino integral.
            return Result<ResultadoTesteEnvioAdminDto>.Fail(
                $"Falha ao chamar a API: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
