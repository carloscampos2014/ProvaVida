using Bogus;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Mobile.Application.Account;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Tests.Services;

/// <summary>
/// Testes unitários para <see cref="ExcluirContaMobileService"/>.
/// </summary>
public class ExcluirContaMobileServiceTests
{
    private readonly Mock<IApiClient> _apiClientMock;
    private readonly Mock<ISessionManager> _sessionManagerMock;
    private readonly Mock<ITokenRepository> _tokenRepositoryMock;
    private readonly Mock<ITokenManager> _tokenManagerMock;
    private readonly Mock<ILembreteCheckinService> _lembretesMock;
    private readonly Mock<ILogger<ExcluirContaMobileService>> _loggerMock;
    private readonly ExcluirContaMobileService _service;
    private readonly Faker _faker;

    public ExcluirContaMobileServiceTests()
    {
        _apiClientMock = new Mock<IApiClient>();
        _sessionManagerMock = new Mock<ISessionManager>();
        _tokenRepositoryMock = new Mock<ITokenRepository>();
        _tokenManagerMock = new Mock<ITokenManager>();
        _lembretesMock = new Mock<ILembreteCheckinService>();
        _loggerMock = new Mock<ILogger<ExcluirContaMobileService>>();
        _service = new ExcluirContaMobileService(
            _apiClientMock.Object,
            _sessionManagerMock.Object,
            _tokenRepositoryMock.Object,
            _tokenManagerMock.Object,
            _lembretesMock.Object,
            _loggerMock.Object);
        _faker = new Faker("pt_BR");
    }

    // ── Cenário 1: Sucesso ─────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoExclusaoBemSucedida_DeveRetornarSucesso()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaAnterior = "minha_senha";
        var senhaHashAnterior = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHashAnterior,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        // TokenManager devolve o token já renovado (access token guardado vencido)
        _tokenManagerMock
            .Setup(m => m.GetAccessTokenAsync())
            .ReturnsAsync("token_renovado");

        _apiClientMock
            .Setup(c => c.DeleteAsync(It.IsAny<string>(), It.IsAny<ExcluirContaRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _sessionManagerMock
            .Setup(s => s.ClearSessionAsync())
            .Returns(Task.CompletedTask);

        _tokenRepositoryMock
            .Setup(r => r.DeleteByUsuarioIdAsync(usuarioId))
            .Returns(Task.CompletedTask);

        // Act
        var resultado = await _service.ExecuteAsync(senhaAnterior);

        // Assert
        resultado.Success.Should().BeTrue();
        _sessionManagerMock.Verify(s => s.ClearSessionAsync(), Times.Once);
        _tokenRepositoryMock.Verify(r => r.DeleteByUsuarioIdAsync(usuarioId), Times.Once);
        // O DELETE usa o token renovado pelo TokenManager, não o guardado vencido
        _apiClientMock.Verify(c => c.DeleteAsync(
            "account", It.IsAny<ExcluirContaRequest>(), "token_renovado", It.IsAny<CancellationToken>()), Times.Once);
        // Fase 6 (RF-605.2): exclusão cancela os lembretes e apaga o estado
        _lembretesMock.Verify(l => l.CancelarAsync(true), Times.Once);
    }

    // ── Cenário 2: Falha - Senha vazia ────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaVazia_DeveRetornarFalha()
    {
        // Arrange
        var senhaVazia = string.Empty;

        // Act
        var resultado = await _service.ExecuteAsync(senhaVazia);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 3: Falha - Nenhuma sessão ativa ────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoNenhumaSessao_DeveRetornarFalha()
    {
        // Arrange
        var senhaAnterior = "minha_senha";

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync((Usuario?)null);

        // Act
        var resultado = await _service.ExecuteAsync(senhaAnterior);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 4: Falha - Nenhum token armazenado ────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoNenhumToken_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaAnterior = "minha_senha";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678",
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        _tokenManagerMock
            .Setup(m => m.GetAccessTokenAsync())
            .ReturnsAsync(string.Empty);

        // Act
        var resultado = await _service.ExecuteAsync(senhaAnterior);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 5: Falha - Senha incorreta (API retorna 403) ────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaIncorreta_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaAnterior = "senha_errada";
        var senhaHashAnterior = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHashAnterior,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        // TokenManager devolve o token já renovado (access token guardado vencido)
        _tokenManagerMock
            .Setup(m => m.GetAccessTokenAsync())
            .ReturnsAsync("token_renovado");

        _apiClientMock
            .Setup(c => c.DeleteAsync(It.IsAny<string>(), It.IsAny<ExcluirContaRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Forbidden", null, System.Net.HttpStatusCode.Forbidden));

        // Act
        var resultado = await _service.ExecuteAsync(senhaAnterior);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 6: Falha - Erro de servidor ───────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoErroDoServidor_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaAnterior = "minha_senha";
        var senhaHashAnterior = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHashAnterior,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _sessionManagerMock
            .Setup(s => s.GetCurrentUserAsync())
            .ReturnsAsync(usuario);

        // TokenManager devolve o token já renovado (access token guardado vencido)
        _tokenManagerMock
            .Setup(m => m.GetAccessTokenAsync())
            .ReturnsAsync("token_renovado");

        _apiClientMock
            .Setup(c => c.DeleteAsync(It.IsAny<string>(), It.IsAny<ExcluirContaRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Server Error", null, System.Net.HttpStatusCode.InternalServerError));

        // Act
        var resultado = await _service.ExecuteAsync(senhaAnterior);

        // Assert
        resultado.Success.Should().BeFalse();
    }
}
