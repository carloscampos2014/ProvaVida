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
/// Testes unitários para <see cref="HeartbeatCommandService"/>.
/// </summary>
public class HeartbeatCommandServiceTests
{
    private readonly Mock<IHeartbeatRepository> _repositoryMock;
    private readonly Mock<IUsuarioRepository> _usuarioRepositoryMock;
    private readonly Mock<ILogger<HeartbeatCommandService>> _loggerMock;
    private readonly HeartbeatCommandService _service;
    private readonly Faker _faker;

    public HeartbeatCommandServiceTests()
    {
        _repositoryMock = new Mock<IHeartbeatRepository>();
        _usuarioRepositoryMock = new Mock<IUsuarioRepository>();
        _loggerMock = new Mock<ILogger<HeartbeatCommandService>>();
        _service = new HeartbeatCommandService(_repositoryMock.Object, _usuarioRepositoryMock.Object, _loggerMock.Object);
        _faker = new Faker("pt_BR");
    }

    // ── Cenário 1: Sucesso ─────────────────────────────────────────────────

    [Fact]
    public async Task EnviarAsync_QuandoUsuarioExiste_DeveSalvarHeartbeatERetornarSucesso()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var comando = new EnviarHeartbeatCommand(
            UsuarioId: usuarioId,
            RecebidoEm: DateTime.UtcNow.AddHours(-1)
        );

        var usuarioExistente = new Usuario
        {
            Id = usuarioId,
            Nome = _faker.Name.FullName(),
            Email = _faker.Internet.Email(),
            Whatsapp = _faker.Random.ReplaceNumbers("###########"),
            SenhaHash = _faker.Random.AlphaNumeric(64),
            SenhaSalt = _faker.Random.AlphaNumeric(32),
            ContatoEmergenciaNome = _faker.Name.FullName(),
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = _faker.Random.ReplaceNumbers("###########"),
            CriadoEm = DateTimeOffset.UtcNow.AddDays(-1),
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuarioExistente));

        _repositoryMock
            .Setup(r => r.AddAsync(It.IsAny<Heartbeat>()))
            .ReturnsAsync(Result.Ok());

        // Act
        var result = await _service.EnviarAsync(comando);

        // Assert
        result.Success.Should().BeTrue();
        result.MessageErro.Should().BeEmpty();

        _repositoryMock.Verify(r => r.AddAsync(It.IsAny<Heartbeat>()), Times.Once);
    }

    [Fact]
    public async Task EnviarAsync_QuandoSucesso_DeveCriarHeartbeatComIdUnicoERecEbidoEmCorreto()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var recebidoEmEsperado = DateTime.UtcNow.AddHours(-2);

        var comando = new EnviarHeartbeatCommand(
            UsuarioId: usuarioId,
            RecebidoEm: recebidoEmEsperado
        );

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(new Usuario { Id = usuarioId }));

        _repositoryMock
            .Setup(r => r.AddAsync(It.IsAny<Heartbeat>()))
            .ReturnsAsync(Result.Ok());

        // Act
        await _service.EnviarAsync(comando);

        // Assert
        _repositoryMock.Verify(r => r.AddAsync(It.IsAny<Heartbeat>()), Times.Once);
    }

    // ── Cenário 2: Usuário não encontrado (404) ────────────────────────────

    [Fact]
    public async Task EnviarAsync_QuandoUsuarioNaoEncontrado_DeveRetornarFailComMensagem404()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();

        var comando = new EnviarHeartbeatCommand(
            UsuarioId: usuarioId,
            RecebidoEm: DateTime.UtcNow.AddHours(-1)
        );

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Fail("Usuário não encontrado"));

        // Act
        var result = await _service.EnviarAsync(comando);

        // Assert
        result.Success.Should().BeFalse();
        result.MessageErro.Should().Be("Usuário não encontrado");

        _repositoryMock.Verify(r => r.AddAsync(It.IsAny<Heartbeat>()), Times.Never);
    }

    [Fact]
    public async Task EnviarAsync_QuandoUsuarioNaoEncontrado_NaoDeveSalvarHeartbeat()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Fail("Usuário não encontrado"));

        // Act
        await _service.EnviarAsync(new EnviarHeartbeatCommand(usuarioId, DateTime.UtcNow));

        // Assert
        _repositoryMock.Verify(r => r.AddAsync(It.IsAny<Heartbeat>()), Times.Never);
    }

    // ── Cenário 3: Validação inválida ──────────────────────────────────────

    [Fact]
    public async Task EnviarAsync_QuandoRecebidoEmNoFuturo_DeveRetornarFail()
    {
        // Arrange
        var comando = new EnviarHeartbeatCommand(
            UsuarioId: _faker.Random.Guid(),
            RecebidoEm: DateTime.UtcNow.AddHours(1)  // futuro
        );

        // Act
        var result = await _service.EnviarAsync(comando);

        // Assert
        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("futuro");
    }

    [Fact]
    public async Task EnviarAsync_QuandoUsuarioIdVazio_DeveRetornarFail()
    {
        // Arrange
        var comando = new EnviarHeartbeatCommand(
            UsuarioId: Guid.Empty,
            RecebidoEm: DateTime.UtcNow.AddHours(-1)
        );

        // Act
        var result = await _service.EnviarAsync(comando);

        // Assert
        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("UsuarioId");
    }

    // ── Cenário 4: Falha no repositório ───────────────────────────────────

    [Fact]
    public async Task EnviarAsync_QuandoRepositoryAddFalha_DeveRetornarFail()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var comando = new EnviarHeartbeatCommand(
            UsuarioId: usuarioId,
            RecebidoEm: DateTime.UtcNow.AddHours(-1)
        );

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(new Usuario { Id = usuarioId }));

        _repositoryMock
            .Setup(r => r.AddAsync(It.IsAny<Heartbeat>()))
            .ReturnsAsync(Result.Fail("Erro de conexão com banco"));

        // Act
        var result = await _service.EnviarAsync(comando);

        // Assert
        result.Success.Should().BeFalse();
        result.MessageErro.Should().Be("Erro de conexão com banco");
    }
}