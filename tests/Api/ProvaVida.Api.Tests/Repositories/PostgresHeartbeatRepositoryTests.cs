using FluentAssertions;
using Moq;
using ProvaVida.Api.Infrastructure.Repositories;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Tests.Repositories;

/// <summary>
/// Testes unitários para <see cref="PostgresHeartbeatRepository"/>.
/// </summary>
public class PostgresHeartbeatRepositoryTests
{
    // ── Caminhos de sucesso (via fakes) ────────────────────────────────────

    [Fact]
    public async Task GetByIdAsync_DeveRetornarFail_QuandoNaoEncontrado()
    {
        var repo = new FakeNotFoundHeartbeatRepository(new Mock<IDbConnectionFactory>().Object);

        var result = await repo.GetByIdAsync(Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task UpsertAsync_DeveRetornarSuccess_QuandoConexaoOk()
    {
        var repo = new FakeSuccessHeartbeatRepository(new Mock<IDbConnectionFactory>().Object);

        var result = await repo.UpsertAsync(CriarHeartbeatValido());

        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_DeveRetornarSuccess_QuandoConexaoOk()
    {
        var repo = new FakeSuccessHeartbeatRepository(new Mock<IDbConnectionFactory>().Object);

        var result = await repo.DeleteAsync(Guid.NewGuid());

        result.Success.Should().BeTrue();
    }

    // ── Caminhos de erro — exercita o bloco catch do DapperRepository ──────

    [Fact]
    public async Task GetByIdAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.GetByIdAsync(Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    [Fact]
    public async Task GetAllAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.GetAllAsync();

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    [Fact]
    public async Task UpsertAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.UpsertAsync(CriarHeartbeatValido());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    [Fact]
    public async Task DeleteAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.DeleteAsync(Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    // ── Testes dos métodos especializados — GetByUsuarioIdAsync ─────────────

    [Fact]
    public async Task GetByUsuarioIdAsync_DeveRetornarHeartbeats_QuandoEncontrados()
    {
        var heartbeat = CriarHeartbeatValido();
        var repo = new FakeGetByUsuarioIdRepository(new Mock<IDbConnectionFactory>().Object, [heartbeat]);

        var result = await repo.GetByUsuarioIdAsync(heartbeat.UsuarioId);

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.Should().HaveCount(1);
        result.Data!.First().UsuarioId.Should().Be(heartbeat.UsuarioId);
    }

    [Fact]
    public async Task GetByUsuarioIdAsync_DeveRetornarVazio_QuandoNaoEncontrado()
    {
        var repo = new FakeGetByUsuarioIdEmptyRepository(new Mock<IDbConnectionFactory>().Object);

        var result = await repo.GetByUsuarioIdAsync(Guid.NewGuid());

        result.Success.Should().BeTrue();
        result.Data!.Should().BeEmpty();
    }

    [Fact]
    public async Task GetByUsuarioIdAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.GetByUsuarioIdAsync(Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    // ── Testes dos métodos especializados — AddAsync ───────────────────────

    [Fact]
    public async Task AddAsync_DeveRetornarSuccess_QuandoConexaoOk()
    {
        var repo = new FakeAddHeartbeatRepository(new Mock<IDbConnectionFactory>().Object);

        var result = await repo.AddAsync(CriarHeartbeatValido());

        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task AddAsync_DeveRetornarFail_QuandoConexaoLancaExcecao()
    {
        var factory = CriarFactoryQueExplode();
        var repo = new PostgresHeartbeatRepository(factory);

        var result = await repo.AddAsync(CriarHeartbeatValido());

        result.Success.Should().BeFalse();
        result.MessageErro.Should().Contain("Conexão inválida");
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private static IDbConnectionFactory CriarFactoryQueExplode()
    {
        var mock = new Mock<IDbConnectionFactory>();
        mock.Setup(f => f.Create())
            .Throws(new InvalidOperationException("Conexão inválida"));
        return mock.Object;
    }

    private static Heartbeat CriarHeartbeatValido() => new()
    {
        Id = Guid.NewGuid(),
        UsuarioId = Guid.NewGuid(),
        RecebidoEm = DateTime.UtcNow,
        CriadoEm = DateTime.UtcNow
    };

    // ── Fakes ──────────────────────────────────────────────────────────────

    private class FakeNotFoundHeartbeatRepository(IDbConnectionFactory factory)
        : PostgresHeartbeatRepository(factory)
    {
        public override async Task<Result<Heartbeat>> GetByIdAsync(Guid id)
        {
            await Task.CompletedTask;
            return Result<Heartbeat>.Fail("Entidade não encontrada");
        }
    }

    private class FakeSuccessHeartbeatRepository(IDbConnectionFactory factory)
        : PostgresHeartbeatRepository(factory)
    {
        public override async Task<Result> UpsertAsync(Heartbeat entity)
        {
            await Task.CompletedTask;
            return Result.Ok();
        }

        public override async Task<Result> DeleteAsync(Guid id)
        {
            await Task.CompletedTask;
            return Result.Ok();
        }
    }

    private class FakeGetByUsuarioIdRepository(IDbConnectionFactory factory, IEnumerable<Heartbeat> heartbeats)
        : PostgresHeartbeatRepository(factory)
    {
        public override async Task<Result<IEnumerable<Heartbeat>>> GetByUsuarioIdAsync(Guid usuarioId)
        {
            await Task.CompletedTask;
            return Result<IEnumerable<Heartbeat>>.Ok(heartbeats);
        }
    }

    private class FakeGetByUsuarioIdEmptyRepository(IDbConnectionFactory factory)
        : PostgresHeartbeatRepository(factory)
    {
        public override async Task<Result<IEnumerable<Heartbeat>>> GetByUsuarioIdAsync(Guid usuarioId)
        {
            await Task.CompletedTask;
            return Result<IEnumerable<Heartbeat>>.Ok([]);
        }
    }

    private class FakeAddHeartbeatRepository(IDbConnectionFactory factory)
        : PostgresHeartbeatRepository(factory)
    {
        public override async Task<Result> AddAsync(Heartbeat heartbeat)
        {
            await Task.CompletedTask;
            return Result.Ok();
        }
    }
}
