using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Mobile.Application.Account;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Lembretes;

namespace ProvaVida.Mobile.Tests.Services;

/// <summary>
/// Testes do <see cref="LogoffService"/>, incluindo o gatilho de lembrete
/// local da Fase 6 (task 6.3): logoff cancela todos os lembretes mantendo o
/// estado para o próximo login do mesmo usuário (RF-605.1).
/// </summary>
public class LogoffServiceTests
{
    private readonly Mock<ISessionManager> _mockSession = new();
    private readonly Mock<ILembreteCheckinService> _mockLembretes = new();
    private readonly Mock<ILogger<LogoffService>> _mockLogger = new();

    private LogoffService CriarSut() => new(
        _mockSession.Object,
        _mockLembretes.Object,
        _mockLogger.Object);

    [Fact]
    public async Task ExecuteAsync_DeveLimparSessaoECancelarLembretesMantendoEstado()
    {
        var resultado = await CriarSut().ExecuteAsync();

        resultado.Success.Should().BeTrue();
        _mockSession.Verify(s => s.ClearSessionAsync(), Times.Once);
        _mockLembretes.Verify(l => l.CancelarAsync(false), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_QuandoLimpezaFalha_DeveRetornarSucessoMesmoAssim()
    {
        _mockSession
            .Setup(s => s.ClearSessionAsync())
            .ThrowsAsync(new InvalidOperationException("falha simulada"));

        var resultado = await CriarSut().ExecuteAsync();

        // Best-effort de sempre: erro na limpeza local não vira erro para o usuário
        resultado.Success.Should().BeTrue();
    }
}
