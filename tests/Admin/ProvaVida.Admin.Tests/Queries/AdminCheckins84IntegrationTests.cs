using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Infrastructure;
using ProvaVida.Admin.Infrastructure.Queries;
using Testcontainers.PostgreSql;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Integração da 8.4 (RF-804): isolamento por usuário, período sobre a
/// data local, ordem mais recentes primeiro, paginação, vazio, usuário
/// inexistente, último heartbeat, atraso pelo critério da Fase 7 e
/// localização nunca exposta, contra PostgreSQL real.
/// </summary>
[Trait("Category", "Integration")]
public class AdminCheckins84IntegrationTests
    : IClassFixture<AdminCheckins84Fixture>, IAsyncLifetime
{
    private readonly AdminCheckins84Fixture _fixture;
    private AdminCheckinsQueryService _query => _fixture.Query;

    public AdminCheckins84IntegrationTests(AdminCheckins84Fixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync() => await ExecutarAsync(
        "DELETE FROM checkins; DELETE FROM heartbeats; DELETE FROM usuarios;");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Listar_IsolaUsuario_PeriodoOrdemHeartbeatEAtraso()
    {
        var ana = await InserirUsuarioAsync("Ana", "ana@teste.com",
            criadoEm: DateTimeOffset.UtcNow.AddDays(-30));
        var beto = await InserirUsuarioAsync("Beto", "beto@teste.com",
            criadoEm: DateTimeOffset.UtcNow.AddDays(-30));

        var hojeSp = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);
        var d1 = hojeSp.AddDays(-12);
        var d2 = hojeSp.AddDays(-11);
        var d3 = hojeSp.AddDays(-10);

        // Ana: três dias seguidos antigos (atrasada); Beto no mesmo
        // período não pode vazar para a consulta dela. Latitude/
        // longitude gravadas com valores reconhecíveis — não podem
        // aparecer em lugar nenhum do resultado (RF-804.3).
        await InserirCheckinAsync(ana, d1,
            new DateTimeOffset(d1.ToDateTime(new TimeOnly(23, 0)), TimeSpan.Zero));
        await InserirCheckinAsync(ana, d2,
            new DateTimeOffset(d3.ToDateTime(new TimeOnly(2, 0)), TimeSpan.Zero));
        await InserirCheckinAsync(ana, d3,
            new DateTimeOffset(d3.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));
        await InserirCheckinAsync(beto, d3,
            new DateTimeOffset(d3.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));
        var heartbeat = new DateTimeOffset(
            hojeSp.AddDays(-8).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        await InserirHeartbeatAsync(ana, heartbeat.AddHours(-2));
        await InserirHeartbeatAsync(ana, heartbeat);
        await InserirHeartbeatAsync(beto, heartbeat.AddDays(1));

        var tudo = await _query.ListarDoUsuarioAsync(
            new FiltroCheckinsAdmin { UsuarioId = ana });
        tudo.Success.Should().BeTrue(tudo.MessageErro);
        tudo.Data!.UsuarioNome.Should().Be("Ana");
        tudo.Data.Total.Should().Be(3);
        tudo.Data.Itens.Select(i => i.Data).Should().Equal(d3, d2, d1);
        tudo.Data.UltimoCheckin.Should().Be(d3);
        tudo.Data.UltimoHeartbeat.Should().Be(heartbeat);
        tudo.Data.CheckinAtrasado.Should().BeTrue();
        tudo.Data.DiasDesdeUltimoCheckin.Should()
            .Be(tudo.Data.Hoje.DayNumber - d3.DayNumber);
        tudo.Data.ToString().Should().NotContain("-23.5505");

        // Período sobre a data local, extremos inclusivos.
        var periodo = await _query.ListarDoUsuarioAsync(new FiltroCheckinsAdmin
        {
            UsuarioId = ana,
            De = d2,
            Ate = d2,
        });
        periodo.Data!.Total.Should().Be(1);
        periodo.Data.Itens.Single().Data.Should().Be(d2);
        // Cabeçalho não muda com o filtro de período.
        periodo.Data.UltimoCheckin.Should().Be(d3);

        var fora = await _query.ListarDoUsuarioAsync(new FiltroCheckinsAdmin
        {
            UsuarioId = ana, De = hojeSp.AddDays(30),
        });
        fora.Data!.Total.Should().Be(0);
        fora.Data.Itens.Should().BeEmpty();
    }

    [Fact]
    public async Task Listar_PaginacaoVazioInexistenteECheckinHojeNaoAtrasa()
    {
        var hojeSp = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);
        var ana = await InserirUsuarioAsync("Ana", "ana@teste.com",
            criadoEm: DateTimeOffset.UtcNow.AddDays(-30));
        for (var i = 0; i < 3; i++)
            await InserirCheckinAsync(ana, hojeSp.AddDays(-i),
                DateTimeOffset.UtcNow.AddDays(-i));

        var pagina2 = await _query.ListarDoUsuarioAsync(new FiltroCheckinsAdmin
        {
            UsuarioId = ana, Pagina = 2, TamanhoPagina = 2,
        });
        pagina2.Data!.Total.Should().Be(3);
        pagina2.Data.Itens.Should().ContainSingle();
        pagina2.Data.TotalPaginas.Should().Be(2);
        pagina2.Data.CheckinAtrasado.Should().BeFalse();
        pagina2.Data.DiasDesdeUltimoCheckin.Should().Be(0);

        // Usuário existe e nunca fez check-in: conta nova não atrasa
        // (48h da Fase 7), página vazia, sem heartbeat.
        var novo = await InserirUsuarioAsync("Novo", "novo@teste.com",
            criadoEm: DateTimeOffset.UtcNow);
        var vazio = await _query.ListarDoUsuarioAsync(
            new FiltroCheckinsAdmin { UsuarioId = novo });
        vazio.Success.Should().BeTrue(vazio.MessageErro);
        vazio.Data!.Total.Should().Be(0);
        vazio.Data.Itens.Should().BeEmpty();
        vazio.Data.UltimoCheckin.Should().BeNull();
        vazio.Data.UltimoHeartbeat.Should().BeNull();
        vazio.Data.CheckinAtrasado.Should().BeFalse();

        var inexistente = await _query.ListarDoUsuarioAsync(
            new FiltroCheckinsAdmin { UsuarioId = Guid.NewGuid() });
        inexistente.Success.Should().BeTrue(inexistente.MessageErro);
        inexistente.Data.Should().BeNull();

        var invertido = await _query.ListarDoUsuarioAsync(new FiltroCheckinsAdmin
        {
            UsuarioId = ana,
            De = new DateOnly(2027, 1, 10),
            Ate = new DateOnly(2027, 1, 1),
        });
        invertido.Success.Should().BeFalse();
    }

    private async Task<Guid> InserirUsuarioAsync(
        string nome, string email, DateTimeOffset criadoEm)
    {
        var id = Guid.NewGuid();
        await ExecutarAsync("""
            INSERT INTO usuarios (id, nome, email, whatsapp, senha_hash, criado_em)
            VALUES (@id, @nome, @email, '11999999999', 'hash', @criado)
            """, ("@id", id), ("@nome", nome), ("@email", email),
            ("@criado", criadoEm));
        return id;
    }

    private Task InserirCheckinAsync(
        Guid usuarioId, DateOnly data, DateTimeOffset criadoEm) =>
        ExecutarAsync("""
            INSERT INTO checkins (id, usuario_id, data, latitude, longitude,
                identificacao_aparelho, sincronizado, criado_em)
            VALUES (@id, @u, @data, -23.5505, -46.6333, 'aparelho', TRUE, @criado)
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId),
            ("@data", data.ToDateTime(TimeOnly.MinValue).Date),
            ("@criado", criadoEm));

    private Task InserirHeartbeatAsync(Guid usuarioId, DateTimeOffset recebidoEm) =>
        ExecutarAsync("""
            INSERT INTO heartbeats (id, usuario_id, recebido_em, criado_em)
            VALUES (@id, @u, @recebido, @recebido)
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId),
            ("@recebido", recebidoEm));

    private async Task ExecutarAsync(
        string sql, params (string Nome, object Valor)[] parametros)
    {
        using var conn = _fixture.Factory.Create();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (nome, valor) in parametros)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = nome;
            p.Value = valor;
            cmd.Parameters.Add(p);
        }

        cmd.ExecuteNonQuery();
        await Task.CompletedTask;
    }
}

/// <summary>Container PostgreSQL único da classe, schema mínimo da 8.4.</summary>
public sealed class AdminCheckins84Fixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    public AdminConnectionFactory Factory { get; private set; } = null!;
    public AdminCheckinsQueryService Query { get; private set; } = null!;

    public AdminCheckins84Fixture()
    {
        var dockerEndpoint = Environment.GetEnvironmentVariable("DOCKER_HOST")
            ?? "tcp://localhost:2375";
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDockerEndpoint(dockerEndpoint)
            .WithDatabase("provavida_admin_84_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Factory = new AdminConnectionFactory(_postgres.GetConnectionString());
        Query = new AdminCheckinsQueryService(Factory);
        using var conn = Factory.Create();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE usuarios (
                id UUID PRIMARY KEY, nome TEXT NOT NULL, email TEXT NOT NULL UNIQUE,
                whatsapp TEXT NOT NULL, senha_hash TEXT NOT NULL,
                contato_emergencia_nome TEXT NOT NULL DEFAULT '',
                contato_emergencia_email TEXT NOT NULL DEFAULT '',
                contato_emergencia_whatsapp TEXT NOT NULL DEFAULT '',
                criado_em TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                atualizado_em TIMESTAMPTZ NOT NULL DEFAULT NOW());
            CREATE TABLE checkins (
                id UUID PRIMARY KEY,
                usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
                data DATE NOT NULL, latitude FLOAT8 NOT NULL, longitude FLOAT8 NOT NULL,
                identificacao_aparelho TEXT NOT NULL,
                sincronizado BOOLEAN NOT NULL DEFAULT FALSE,
                criado_em TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                CONSTRAINT uq_checkin_usuario_data UNIQUE (usuario_id, data));
            CREATE TABLE heartbeats (
                id UUID PRIMARY KEY,
                usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
                recebido_em TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                criado_em TIMESTAMPTZ NOT NULL DEFAULT NOW());
            """;
        cmd.ExecuteNonQuery();
        await Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _postgres.StopAsync();
}
