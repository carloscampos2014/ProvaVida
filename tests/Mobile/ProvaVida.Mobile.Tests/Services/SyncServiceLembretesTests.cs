using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Mobile.Application.Auth;
using ProvaVida.Mobile.Application.Http;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Mobile.Application.Navigation;
using ProvaVida.Mobile.Application.Services;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Tests.Services;

/// <summary>
/// Testes dos gatilhos de lembrete local no <see cref="SyncService"/> (Fase 6,
/// task 6.3): pull concluído recalcula (RF-604.2); conta deletada no servidor
/// cancela e apaga o estado (RF-605.2).
/// </summary>
public class SyncServiceLembretesTests
{
    private readonly Mock<ISessionManager> _mockSession = new();
    private readonly Mock<ICheckinRepository> _mockCheckinRepo = new();
    private readonly Mock<ITokenManager> _mockTokenManager = new();
    private readonly Mock<IAppNavigation> _mockNavigation = new();
    private readonly Mock<ILembreteCheckinService> _mockLembretes = new();
    private readonly Mock<ILogger<SyncService>> _mockLogger = new();
    private readonly ApiClientFake _apiClient = new();

    private SyncService CriarSut() => new(
        _mockSession.Object,
        _mockCheckinRepo.Object,
        _mockTokenManager.Object,
        _apiClient,
        _mockNavigation.Object,
        _mockLembretes.Object,
        _mockLogger.Object);

    private static Usuario CriarUsuario() => new()
    {
        Id = Guid.NewGuid(),
        Nome = "João Silva",
        Email = "joao@teste.com",
        Whatsapp = "11999999999",
        SenhaHash = new string('a', 64),
        ContatoEmergenciaNome = "Maria",
        ContatoEmergenciaEmail = "maria@teste.com",
        ContatoEmergenciaWhatsapp = "11988888888",
        CriadoEm = DateTimeOffset.UtcNow,
        AtualizadoEm = DateTimeOffset.UtcNow
    };

    private void ConfigurarSessaoEToken(Usuario usuario)
    {
        _mockSession.Setup(s => s.GetCurrentUserAsync()).ReturnsAsync(usuario);
        _mockTokenManager.Setup(t => t.GetAccessTokenAsync()).ReturnsAsync("fake-token");
    }

    [Fact]
    public async Task PullAsync_ComCheckinDeOutroAparelho_DeveRecalcularLembretes()
    {
        var usuario = CriarUsuario();
        ConfigurarSessaoEToken(usuario);
        _apiClient.Status = "ok";
        _apiClient.Data =
        [
            new SyncPullResponse(
                usuario.Id,
                DateOnly.FromDateTime(DateTime.Today),
                -23.5505,
                -46.6333,
                "OutroAparelho")
        ];
        _mockCheckinRepo
            .Setup(r => r.GetByUsuarioIdAndDataAsync(usuario.Id, It.IsAny<DateOnly>()))
            .ReturnsAsync(Result<Checkin>.Fail("não existe localmente"));
        _mockCheckinRepo
            .Setup(r => r.UpsertAsync(It.IsAny<Checkin>()))
            .ReturnsAsync(Result.Ok());

        var resultado = await CriarSut().PullAsync();

        resultado.Success.Should().BeTrue();
        _mockLembretes.Verify(l => l.RecalcularAsync(usuario.Id), Times.Once);
        _mockLembretes.Verify(l => l.CancelarAsync(It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task PullAsync_SemNovidade_DeveRecalcularLembretesMesmoAssim()
    {
        var usuario = CriarUsuario();
        ConfigurarSessaoEToken(usuario);
        _apiClient.Status = "ok";
        _apiClient.Data = [];

        var resultado = await CriarSut().PullAsync();

        resultado.Success.Should().BeTrue();
        _mockLembretes.Verify(l => l.RecalcularAsync(usuario.Id), Times.Once);
    }

    [Fact]
    public async Task PullAsync_ContaDeletadaNoServidor_DeveCancelarLembretesEApagarEstado()
    {
        var usuario = CriarUsuario();
        ConfigurarSessaoEToken(usuario);
        _apiClient.Status = "account-deleted";
        _apiClient.Data = [];

        var resultado = await CriarSut().PullAsync();

        resultado.Success.Should().BeFalse();
        _mockSession.Verify(s => s.ClearSessionAsync(), Times.Once);
        _mockLembretes.Verify(l => l.CancelarAsync(true), Times.Once);
        _mockLembretes.Verify(l => l.RecalcularAsync(It.IsAny<Guid>()), Times.Never);
        _mockNavigation.Verify(n => n.NavigateToLoginAsync(), Times.Once);
    }

    [Fact]
    public async Task PullAsync_404_DeveCancelarLembretesEApagarEstado()
    {
        var usuario = CriarUsuario();
        ConfigurarSessaoEToken(usuario);
        _apiClient.ExcecaoGet = new HttpRequestException("Not Found", null, HttpStatusCode.NotFound);

        var resultado = await CriarSut().PullAsync();

        resultado.Success.Should().BeFalse();
        _mockLembretes.Verify(l => l.CancelarAsync(true), Times.Once);
        _mockLembretes.Verify(l => l.RecalcularAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task PullAsync_SemUsuarioLogado_NaoDeveTocarNosLembretes()
    {
        _mockSession.Setup(s => s.GetCurrentUserAsync()).ReturnsAsync((Usuario?)null);

        var resultado = await CriarSut().PullAsync();

        resultado.Success.Should().BeFalse();
        _mockLembretes.Verify(l => l.RecalcularAsync(It.IsAny<Guid>()), Times.Never);
        _mockLembretes.Verify(l => l.CancelarAsync(It.IsAny<bool>()), Times.Never);
    }

    /// <summary>
    /// Fake de <see cref="IApiClient"/> só para o GET do pull. O wrapper de
    /// resposta do SyncService é um record privado; o fake monta a instância
    /// pelo construtor do tipo genérico pedido, sem <c>dynamic</c>.
    /// </summary>
    private sealed class ApiClientFake : IApiClient
    {
        public string Status { get; set; } = "ok";

        public IReadOnlyList<SyncPullResponse> Data { get; set; } = [];

        public Exception? ExcecaoGet { get; set; }

        public Task<TResponse?> GetAsync<TResponse>(
            string endpoint,
            string accessToken,
            CancellationToken cancellationToken = default)
        {
            if (ExcecaoGet is not null)
                throw ExcecaoGet;

            var construtor = typeof(TResponse).GetConstructors().Single();
            var instancia = construtor.Invoke([Status, Data]);
            return Task.FromResult((TResponse?)instancia);
        }

        public Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest request,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest request,
            string accessToken,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<TResponse?> PutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest request,
            string accessToken,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task DeleteAsync<TRequest>(
            string endpoint,
            TRequest request,
            string accessToken,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }
}
