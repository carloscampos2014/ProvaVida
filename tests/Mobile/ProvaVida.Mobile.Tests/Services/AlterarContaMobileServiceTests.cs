using Bogus;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Mobile.Application.Account;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Tests.Services;

/// <summary>
/// Testes unitários para <see cref="AlterarContaMobileService"/>.
/// </summary>
public class AlterarContaMobileServiceTests
{
    private readonly Mock<IApiClient> _apiClientMock;
    private readonly Mock<ISessionManager> _sessionManagerMock;
    private readonly Mock<ITokenRepository> _tokenRepositoryMock;
    private readonly Mock<ILogger<AlterarContaMobileService>> _loggerMock;
    private readonly AlterarContaMobileService _service;
    private readonly Faker _faker;

    public AlterarContaMobileServiceTests()
    {
        _apiClientMock = new Mock<IApiClient>();
        _sessionManagerMock = new Mock<ISessionManager>();
        _tokenRepositoryMock = new Mock<ITokenRepository>();
        _loggerMock = new Mock<ILogger<AlterarContaMobileService>>();
        _service = new AlterarContaMobileService(
            _apiClientMock.Object,
            _sessionManagerMock.Object,
            _tokenRepositoryMock.Object,
            _loggerMock.Object);
        _faker = new Faker("pt_BR");
    }

    // ── Cenário 1: Sucesso ─────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoAlteracaoBemSucedida_DeveRetornarSucesso()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";
        var senhaAnterior = "minha_senha";
        var senhaHashAnterior = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
            SenhaHash = senhaHashAnterior,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        var usuarioDto = new UsuarioDto(
            usuarioId, novoNome, _faker.Internet.Email(), novoWhatsapp,
            _faker.Person.FirstName, _faker.Internet.Email(), "11987654322",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        var token = new Entities.Token
        {
            AccessToken = "token_acesso",
            RefreshToken = "token_refresh",
            ExpiresIn = 3600,
            UsuarioId = usuarioId,
            CriadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        _tokenRepositoryMock
            .Setup(r => r.GetByUsuarioIdAsync(usuarioId))
            .ReturnsAsync(token);

        _apiClientMock
            .Setup(c => c.PutAsync<AlterarContaRequest, UsuarioDto>(
                It.IsAny<string>(),
                It.IsAny<AlterarContaRequest>(),
                It.IsAny<string>()))
            .ReturnsAsync(usuarioDto);

        _sessionManagerMock
            .Setup(s => s.SaveSessionAsync(It.IsAny<Usuario>(), It.IsAny<string>()))
            .ReturnsAsync(true);

        // Act
        var resultado = await _service.ExecuteAsync(novoNome, novoWhatsapp, senhaAnterior, null);

        // Assert
        resultado.Success.Should().BeTrue();
        _sessionManagerMock.Verify(s => s.SaveSessionAsync(It.IsAny<Usuario>(), It.IsAny<string>()), Times.Once);
    }

    // ── Cenário 2: Falha - Nome vazio ──────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoNomeVazio_DeveRetornarFalha()
    {
        // Arrange
        var novoWhatsapp = "11987654321";
        var senhaAnterior = "minha_senha";

        // Act
        var resultado = await _service.ExecuteAsync(string.Empty, novoWhatsapp, senhaAnterior, null);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 3: Falha - WhatsApp inválido ───────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoWhatsappInvalido_DeveRetornarFalha()
    {
        // Arrange
        var novoNome = _faker.Person.FirstName;
        var novoWhatsappInvalido = "123"; // menos de 10 dígitos
        var senhaAnterior = "minha_senha";

        // Act
        var resultado = await _service.ExecuteAsync(novoNome, novoWhatsappInvalido, senhaAnterior, null);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 4: Falha - Nenhuma sessão ativa ────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoNenhumaSessao_DeveRetornarFalha()
    {
        // Arrange
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";
        var senhaAnterior = "minha_senha";

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync((Usuario?)null);

        // Act
        var resultado = await _service.ExecuteAsync(novoNome, novoWhatsapp, senhaAnterior, null);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("sessão");
    }

    // ── Cenário 5: Falha - API retorna 403 (Senha incorreta) ────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaIncorreta_DeveRetornarFalhaComMensagem()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";
        var senhaAnterior = "senha_errada";
        var senhaHashAnterior = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
            SenhaHash = senhaHashAnterior,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        var token = new Entities.Token
        {
            AccessToken = "token_acesso",
            RefreshToken = "token_refresh",
            ExpiresIn = 3600,
            UsuarioId = usuarioId,
            CriadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        _tokenRepositoryMock
            .Setup(r => r.GetByUsuarioIdAsync(usuarioId))
            .ReturnsAsync(token);

        _apiClientMock
            .Setup(c => c.PutAsync<AlterarContaRequest, UsuarioDto>(
                It.IsAny<string>(),
                It.IsAny<AlterarContaRequest>(),
                It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException("Forbidden", null, System.Net.HttpStatusCode.Forbidden));

        // Act
        var resultado = await _service.ExecuteAsync(novoNome, novoWhatsapp, senhaAnterior, null);

        // Assert
        resultado.Success.Should().BeFalse();
    }
}
