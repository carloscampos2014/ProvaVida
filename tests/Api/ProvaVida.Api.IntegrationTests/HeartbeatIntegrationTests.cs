using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;
using ProvaVida.Shared.Dtos;
using Testcontainers.PostgreSql;
using Xunit;
using System.IdentityModel.Tokens.Jwt;

namespace ProvaVida.Api.IntegrationTests;

/// <summary>
/// Testes de integração do endpoint POST /heartbeat.
/// Usa o PostgreSQL existente (provavida-postgres) para evitar problemas com Testcontainers.
/// </summary>
[Trait("Category", "Integration")]
public class HeartbeatIntegrationTests : IAsyncLifetime
{
    private string _connectionString = "Host=127.0.0.1;Port=5432;Database=provavida;Username=postgres;Password=postgres";
    private WebApplicationFactory<Program> _factory = null!;

    /// <summary>Inicializa o contexto de teste usando o PostgreSQL existente.</summary>
    public async Task InitializeAsync()
    {
        // Definir variáveis de ambiente ANTES de criar o WebApplicationFactory
        Environment.SetEnvironmentVariable("DB_CONNECTION_STRING", _connectionString);
        Environment.SetEnvironmentVariable("JWT_SECRET", "heartbeat-integration-test-secret-min32c");

        // Verificar se o PostgreSQL está disponível
        try
        {
            using var conn = new SqlConnection(_connectionString.Replace("Host=", "Server=").Replace("Database=", "Database=").Replace("Username=", "User ID=").Replace("Password=", "Password="));
            await conn.OpenAsync();
        }
        catch
        {
            // Se falhar, tentar com o driver NATIVE do PostgreSQL
            _connectionString = "Host=127.0.0.1;Port=5432;Database=provavida;Username=postgres;Password=postgres";
            Environment.SetEnvironmentVariable("DB_CONNECTION_STRING", _connectionString);
        }

        _factory = new WebApplicationFactory<Program>();
        _ = _factory.Server;
    }

    /// <summary>Para a API e limpa recursos.</summary>
    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        Environment.SetEnvironmentVariable("DB_CONNECTION_STRING", null);
        Environment.SetEnvironmentVariable("JWT_SECRET", null);
    }

    // ────────────────────────── Cenário 1 ──────────────────────────

    [Fact]
    public async Task Post_Heartbeat_ComJwtValido_DeveRetornar200ComHeartbeatResponse()
    {
        // Arrange — registrar usuário real para satisfazer FK heartbeats.usuario_id → usuarios.id
        var (client, usuarioId) = await CriarClienteComUsuarioRealAsync();
        var request = new HeartbeatRequest(
            UsuarioId: usuarioId,
            RecebidoEm: DateTime.UtcNow
        );

        // Act
        var response = await client.PostAsJsonAsync("/heartbeat", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var heartbeat = await response.Content.ReadFromJsonAsync<HeartbeatResponse>();
        heartbeat.Should().NotBeNull();
        heartbeat!.Sucesso.Should().BeTrue();
        heartbeat.RecebidoEm.Should().BeCloseTo(request.RecebidoEm, precision: TimeSpan.FromSeconds(1));
    }

    // ────────────────────────── Cenário 2 ──────────────────────────

    [Fact]
    public async Task Post_Heartbeat_SemJwt_DeveRetornar401()
    {
        // Arrange — cliente sem Authorization header
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var request = new HeartbeatRequest(
            UsuarioId: Guid.NewGuid(),
            RecebidoEm: DateTime.UtcNow
        );

        // Act
        var response = await client.PostAsJsonAsync("/heartbeat", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ────────────────────────── Cenário 3 ──────────────────────────

    [Fact]
    public async Task Post_Heartbeat_UsuarioDeletado_DeveRetornar404()
    {
        // Arrange — criar JWT válido para usuário que não existe no banco
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Criar JWT manualmente para um usuarioId fake (não existe no banco)
        var fakeUsuarioId = Guid.NewGuid();
        var token = CriarJwtParaUsuario(fakeUsuarioId, "heartbeat-integration-test-secret-min32c");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var request = new HeartbeatRequest(
            UsuarioId: fakeUsuarioId,
            RecebidoEm: DateTime.UtcNow
        );

        // Act
        var response = await client.PostAsJsonAsync("/heartbeat", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        doc.RootElement.GetProperty("error").GetString().Should().Be("Usuário não encontrado");
    }

    // ────────────────────── Helpers privados ──────────────────────

    /// <summary>
    /// Registra um novo usuário via /auth/register, faz login via /auth/login e retorna
    /// um cliente HTTP autenticado com o JWT real emitido pela API.
    /// Necessário porque heartbeats.usuario_id tem FK para usuarios.id.
    /// </summary>
    private async Task<(HttpClient client, Guid usuarioId)> CriarClienteComUsuarioRealAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // SHA-256 simulado válido (64 hex chars)
        var sha256Hash = new string('a', 64);
        var email = $"heartbeat_{Guid.NewGuid():N}@test.com";

        // Registrar usuário real no banco
        var registerRequest = new RegisterRequest(
            Nome: "Usuário Teste Heartbeat",
            Email: email,
            Whatsapp: "11999998888",
            SenhaHash: sha256Hash,
            ContatoEmergenciaNome: "Contato Emergência",
            ContatoEmergenciaEmail: "contato@test.com",
            ContatoEmergenciaWhatsapp: "11888887777"
        );
        var registerResponse = await client.PostAsJsonAsync("/auth/register", registerRequest);
        registerResponse.EnsureSuccessStatusCode();

        // Login para obter JWT real com o usuarioId persistido no banco
        var loginResponse = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, sha256Hash));
        loginResponse.EnsureSuccessStatusCode();
        var tokens = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>();

        // Ler o usuarioId direto do response do register (evita parsing de claims JWT)
        using var registerDoc = await JsonDocument.ParseAsync(
            await registerResponse.Content.ReadAsStreamAsync());
        var usuarioId = Guid.Parse(registerDoc.RootElement.GetProperty("id").GetString()!);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        return (client, usuarioId);
    }

    /// <summary>Cria um JWT válido para um usuarioId específico (fake ou real).</summary>
    private string CriarJwtParaUsuario(Guid usuarioId, string secret)
    {
        var key = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            claims: new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId.ToString()) },
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
