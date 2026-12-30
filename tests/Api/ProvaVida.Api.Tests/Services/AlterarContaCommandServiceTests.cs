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
/// Testes unitários para <see cref="AlterarContaCommandService"/>.
/// </summary>
public class AlterarContaCommandServiceTests
{
    private readonly Mock<IUsuarioRepository> _usuarioRepositoryMock;
    private readonly Mock<IRefreshTokenRepository> _refreshTokenRepositoryMock;
    private readonly Mock<ILogger<AlterarContaCommandService>> _loggerMock;
    private readonly AlterarContaCommandService _service;
    private readonly Faker _faker;

    public AlterarContaCommandServiceTests()
    {
        _usuarioRepositoryMock = new Mock<IUsuarioRepository>();
        _refreshTokenRepositoryMock = new Mock<IRefreshTokenRepository>();
        _loggerMock = new Mock<ILogger<AlterarContaCommandService>>();
        _service = new AlterarContaCommandService(
            _usuarioRepositoryMock.Object,
            _refreshTokenRepositoryMock.Object,
            _loggerMock.Object);
        _faker = new Faker("pt_BR");
    }

    // ── Cenário 1: Sucesso ─────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaAnteriorCorreta_DeveAlterarContaERevogatarTokens()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";
        var novoHash = "cafebabe1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
            SenhaHash = senhaHash,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        var command = new AlterarContaCommand(novoNome, novoWhatsapp, "Contato Novo", "contato.novo@exemplo.com", "11987654323", senhaHash, novoHash);

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        _usuarioRepositoryMock
            .Setup(r => r.UpsertAsync(It.IsAny<Usuario>()))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        _refreshTokenRepositoryMock
            .Setup(r => r.RevokeAllByUsuarioIdAsync(usuarioId))
            .Returns(Task.CompletedTask);

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeTrue();
        resultado.Data.Should().NotBeNull();
        resultado.Data!.Nome.Should().Be(novoNome);
        resultado.Data.Whatsapp.Should().Be(novoWhatsapp);
        resultado.Data.ContatoEmergenciaNome.Should().Be("Contato Novo");
        resultado.Data.ContatoEmergenciaEmail.Should().Be("contato.novo@exemplo.com");
        resultado.Data.ContatoEmergenciaWhatsapp.Should().Be("11987654323");
        _refreshTokenRepositoryMock.Verify(r => r.RevokeAllByUsuarioIdAsync(usuarioId), Times.Once);
    }

    // ── Cenário 2: Falha - Usuário não encontrado ──────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoUsuarioNaoExiste_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";
        var novoHash = "cafebabe1234567890abcdef1234567890abcdef1234567890abcdef12345678";

        var command = new AlterarContaCommand(novoNome, novoWhatsapp, "Contato Novo", "contato.novo@exemplo.com", "11987654323", senhaHash, novoHash);

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Fail("Usuário não encontrado"));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("Usuário não encontrado");
    }

    // ── Cenário 3: Falha - Senha anterior incorreta ────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoSenhaAnteriorIncorreta_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHashCorreta = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var senhaHashIncorreta = "badbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbadbad";
        var novoNome = _faker.Person.FirstName;
        var novoWhatsapp = "11987654321";

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
            SenhaHash = senhaHashCorreta,
            ContatoEmergenciaNome = _faker.Person.FirstName,
            ContatoEmergenciaEmail = _faker.Internet.Email(),
            ContatoEmergenciaWhatsapp = "11987654322",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        var command = new AlterarContaCommand(novoNome, novoWhatsapp, "Contato Novo", "contato.novo@exemplo.com", "11987654323", senhaHashIncorreta, null);

        _usuarioRepositoryMock
            .Setup(r => r.GetByIdAsync(usuarioId))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("Senha");
    }

    // ── Cenário 4: Validação - Nome vazio ──────────────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoNomeVazio_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var novoWhatsapp = "11987654321";
        var command = new AlterarContaCommand(string.Empty, novoWhatsapp, "Contato Novo", "contato.novo@exemplo.com", "11987654323", senhaHash, null);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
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

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
    }

    // ── Cenário 5: Validação - WhatsApp inválido ───────────────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoWhatsappInvalido_DeveRetornarFalha()
    {
        // Arrange
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var novoNome = _faker.Person.FirstName;
        var novoWhatsappInvalido = "123"; // menos de 10 dígitos
        var command = new AlterarContaCommand(novoNome, novoWhatsappInvalido, "Contato Novo", "contato.novo@exemplo.com", "11987654323", senhaHash, null);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Antigo",
            Email = _faker.Internet.Email(),
            Whatsapp = "11987654320",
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

        // Act
        var resultado = await _service.ExecuteAsync(usuarioId, command);

        // Assert
        resultado.Success.Should().BeFalse();
    }
    // ── Cenário 6: Validação - E-mail do contato inválido ─────────────────

    [Fact]
    public async Task ExecuteAsync_QuandoEmailContatoInvalido_DeveRetornarFalha()
    {
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var command = new AlterarContaCommand(
            "Nome Novo", "11987654321",
            "Contato Novo", "email-invalido", "11987654323",
            senhaHash, null);

        var resultado = await _service.ExecuteAsync(usuarioId, command);

        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("contato");
        _usuarioRepositoryMock.Verify(r => r.UpsertAsync(It.IsAny<Usuario>()), Times.Never);
    }

    // ── Cenário 7: Validação - WhatsApp do contato inválido ───────────────

    [Fact]
    public async Task ExecuteAsync_QuandoWhatsappContatoInvalido_DeveRetornarFalha()
    {
        var usuarioId = _faker.Random.Guid();
        var senhaHash = "deadbeef1234567890abcdef1234567890abcdef1234567890abcdef12345678";
        var command = new AlterarContaCommand(
            "Nome Novo", "11987654321",
            "Contato Novo", "contato.novo@exemplo.com", "123",
            senhaHash, null);

        var resultado = await _service.ExecuteAsync(usuarioId, command);

        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain("contato");
        _usuarioRepositoryMock.Verify(r => r.UpsertAsync(It.IsAny<Usuario>()), Times.Never);
    }
}
