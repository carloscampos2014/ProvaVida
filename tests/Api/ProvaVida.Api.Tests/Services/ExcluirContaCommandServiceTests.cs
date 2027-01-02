using ProvaVida.Api.Domain.Interfaces;
using Bogus;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Services;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Tests.Services;

/// <summary>
/// Testes unitários para <see cref="ExcluirContaCommandService"/>.
/// </summary>
public class ExcluirContaCommandServiceTests
{
    private readonly Mock<IUsuarioRepository> _usuarioRepositoryMock;
    private readonly Mock<IRefreshTokenRepository> _refreshTokenRepositoryMock;
    private readonly Mock<ICheckinRepository> _checkinRepositoryMock;
    private readonly Mock<ILogger<ExcluirContaCommandService>> _loggerMock;
    private readonly ExcluirContaCommandService _service;
    private readonly Faker _faker;

    public ExcluirContaCommandServiceTests()
    {
        _usuarioRepositoryMock = new Mock<IUsuarioRepository>();
        _refreshTokenRepositoryMock = new Mock<IRefreshTokenRepository>();
        _checkinRepositoryMock = new Mock<ICheckinRepository>();
        _loggerMock = new Mock<ILogger<ExcluirContaCommandService>>();
        _service = new ExcluirContaCommandService(
            _usuarioRepositoryMock.Object,
            _refreshTokenRepositoryMock.Object,
            _checkinRepositoryMock.Object,
            _loggerMock.Object);
        _faker = new Faker("pt_BR");
    }

    // ── Cenário 1: Sucesso ─────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaAnteriorCorreta_DeveExcluirContaECascata()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var command = new ExcluirContaCommand(senhaHash);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHash,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        _checkinRepositoryMock
            .Setup(r => r.DeleteByUsuarioIdAsync(usuarioId))
            .ReturnsAsync(Result.Ok());

        _refreshTokenRepositoryMock
            .Setup(r => r.RevokeAllByUsuarioIdAsync(usuarioId))
            .Returns(Task.CompletedTask);

        _usuarioRepositoryMock
            .Setup(r => r.DeleteAsync(usuarioId))
            .ReturnsAsync(Result.Ok());

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeTrue();
        _checkinRepositoryMock.Verify(r => r.DeleteByUsuarioIdAsync(usuarioId), Times.Once);
        _refreshTokenRepositoryMock.Verify(r => r.RevokeAllByUsuarioIdAsync(usuarioId), Times.Once);
        _usuarioRepositoryMock.Verify(r => r.DeleteAsync(usuarioId), Times.Once);
    }

    // ── Cenário 2: Falha - Usuário não encontrado ──────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoUsuarioNaoExiste_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var command = new ExcluirContaCommand(senhaHash);

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Fail("Usuário não encontrado"));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("Usuário não encontrado");
        _usuarioRepositoryMock.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    // ── Cenário 3: Falha - Senha anterior incorreta ────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaAnteriorIncorreta_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHashCorreta = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var senhaHashIncorreta = "badbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbad";
        var command = new ExcluirContaCommand(senhaHashIncorreta);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHashCorreta,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("Senha");
        _usuarioRepositoryMock.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    // ── Cenário 4: Validação - Senha vazia ────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaVazia_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var command = new ExcluirContaCommand(string.Empty);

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

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        _usuarioRepositoryMock.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    // ── Cenário 5: Cascata - Limpeza parcial com erro ──────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoCheckinDeletionFalha_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var command = new ExcluirContaCommand(senhaHash);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Person.FirstName,
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654321",
            SenhaHash = senhaHash,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        _checkinRepositoryMock
            .Setup(r => r.DeleteByUsuarioIdAsync(usuarioId))
            .ReturnsAsync(Result.Fail("Erro ao deletar check-ins"));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("Erro ao deletar check-ins");
        _usuarioRepositoryMock.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }
}
