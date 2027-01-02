using DotNet.Testcontainers.Builders;
using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Infrastructure;
using ProvaVida.Admin.Infrastructure.Queries;
using Testcontainers.PostgreSql;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Integração da task 8.2: lista/detalhe de usuários (RF-802), episódios por
/// estado, entregas/falhas e séries históricas (RF-808) contra PostgreSQL
/// real. Datas relativas ao dia America/Sao_Paulo para não depender do
/// relógio do CI.
/// </summary>
[Trait("Category", "Integration")]
public class AdminDashboard82IntegrationTests : IClassFixture<AdminDashboard82Fixture>, IAsyncLifetime
{
    private static readonly TimeZoneInfo FusoSp =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private readonly AdminDashboard82Fixture _fixture;
    private AdminConnectionFactory _factory => _fixture.Factory;
    private AdminUsuariosQueryService _usuarios => _fixture.Usuarios;
    private AdminMetricasQueryService _metricas => _fixture.Metricas;

    private static DateOnly HojeSp =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, FusoSp).DateTime);

    public AdminDashboard82IntegrationTests(AdminDashboard82Fixture fixture)
    {
        _fixture = fixture;
    }

    // Container único por classe (menos pressão no CI que um por teste);
    // cada teste começa com as tabelas vazias.
    public async Task InitializeAsync() => await ExecutarAsync(
        "DELETE FROM notificacoes_emergencia; DELETE FROM heartbeats; " +
        "DELETE FROM checkins; DELETE FROM usuarios;");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Listar_MascaraBuscaFiltroAtrasadoEPaginacao()
    {
        var hoje = HojeSp;
        var emDia = await InserirUsuarioAsync("Ana Em Dia", "ana@teste.com",
            InstanteSp(hoje.AddDays(-30), 10));
        await InserirCheckinAsync(emDia, hoje);
        await InserirHeartbeatAsync(emDia, DateTimeOffset.UtcNow);

        var atrasado = await InserirUsuarioAsync("Beto Atrasado", "beto@teste.com",
            InstanteSp(hoje.AddDays(-30), 10));
        await InserirCheckinAsync(atrasado, hoje.AddDays(-3));
        await InserirNotificacaoAsync(atrasado, hoje.AddDays(-3), "episodio", "nenhum",
            "aguardando_resposta", DateTimeOffset.UtcNow);

        // Conta nova sem check-in ainda não é atrasada (critério Fase 7: 48h).
        await InserirUsuarioAsync("Caio Novo", "caio@teste.com", DateTimeOffset.UtcNow);

        var lista = await _usuarios.ListarAsync(new FiltroUsuariosAdmin());
        lista.Success.Should().BeTrue(lista.MessageErro);
        lista.Data!.Total.Should().Be(3);
        lista.Data.Itens.Should().OnlyContain(u => u.EmailMascarado.Contains("***"));
        lista.Data.Itens.Single(u => u.Id == emDia).CheckinAtrasado.Should().BeFalse();
        lista.Data.Itens.Single(u => u.Id == emDia).UltimoHeartbeat.Should().NotBeNull();
        var linhaAtrasado = lista.Data.Itens.Single(u => u.Id == atrasado);
        linhaAtrasado.CheckinAtrasado.Should().BeTrue();
        linhaAtrasado.EstadoEpisodio.Should().Be("aguardando_resposta");
        linhaAtrasado.UltimoCheckin.Should().Be(hoje.AddDays(-3));

        var soAtrasados = await _usuarios.ListarAsync(
            new FiltroUsuariosAdmin { SomenteAtrasados = true });
        soAtrasados.Data!.Itens.Should().ContainSingle(u => u.Id == atrasado);

        var busca = await _usuarios.ListarAsync(new FiltroUsuariosAdmin { Busca = "ana@" });
        busca.Data!.Itens.Should().ContainSingle(u => u.Id == emDia);

        var pagina2 = await _usuarios.ListarAsync(
            new FiltroUsuariosAdmin { Pagina = 2, TamanhoPagina = 2 });
        pagina2.Data!.Total.Should().Be(3);
        pagina2.Data.Itens.Should().ContainSingle();
        pagina2.Data.TotalPaginas.Should().Be(2);
    }

    [Fact]
    public async Task Detalhe_ContatoIntegralEInexistenteNulo()
    {
        var id = await InserirUsuarioAsync("Dora", "dora@teste.com",
            DateTimeOffset.UtcNow.AddDays(-10),
            contatoNome: "Mae da Dora", contatoEmail: "mae@teste.com",
            contatoWhatsapp: "11977776666");

        var detalhe = await _usuarios.ObterDetalheAsync(id);
        detalhe.Success.Should().BeTrue(detalhe.MessageErro);
        detalhe.Data!.Email.Should().Be("dora@teste.com");
        detalhe.Data.ContatoEmergenciaNome.Should().Be("Mae da Dora");
        detalhe.Data.ContatoEmergenciaWhatsapp.Should().Be("11977776666");

        var inexistente = await _usuarios.ObterDetalheAsync(Guid.NewGuid());
        inexistente.Success.Should().BeTrue();
        inexistente.Data.Should().BeNull();
    }

    [Fact]
    public async Task Series_DiaVazioZeroFusoEAcionamentoSemDobrar()
    {
        var hoje = HojeSp;
        // Criado ontem 23:30 SP (= hoje 02:30 UTC): série conta ontem.
        var usuario = await InserirUsuarioAsync("Eva", "eva@teste.com",
            InstanteSp(hoje.AddDays(-1), 23, 30));
        var outro = await InserirUsuarioAsync("Fabio", "fabio@teste.com",
            InstanteSp(hoje.AddDays(-20), 10));
        await InserirCheckinAsync(usuario, hoje);
        await InserirCheckinAsync(outro, hoje.AddDays(-2));

        // Um acionamento, dois canais, mesmo episódio: conta 1.
        await InserirNotificacaoAsync(usuario, hoje.AddDays(-3), "episodio", "nenhum",
            "disparado", InstanteSp(hoje, 3));
        await InserirNotificacaoAsync(usuario, hoje.AddDays(-3), "acionamento", "email",
            "enviado", InstanteSp(hoje, 3));
        await InserirNotificacaoAsync(usuario, hoje.AddDays(-3), "acionamento", "whatsapp",
            "falhou", InstanteSp(hoje, 3));
        await InserirNotificacaoAsync(outro, hoje.AddDays(-4), "episodio", "nenhum",
            "heartbeat_ativo", InstanteSp(hoje.AddDays(-1), 21));

        var series = await _metricas.SeriesHistoricasAsync(7);
        series.Success.Should().BeTrue(series.MessageErro);
        var s = series.Data!;
        s.PeriodoDias.Should().Be(7);
        s.CheckinsPorDia.Should().HaveCount(7);
        s.CheckinsPorDia[^1].Should().Be(new PontoSerieDiaria(hoje, 1));
        s.CheckinsPorDia.Single(p => p.Dia == hoje.AddDays(-2)).Valor.Should().Be(1);
        s.CheckinsPorDia.Single(p => p.Dia == hoje.AddDays(-1)).Valor.Should().Be(0,
            "dia vazio aparece como zero, nunca some do eixo");
        s.NovosUsuariosPorDia.Single(p => p.Dia == hoje.AddDays(-1)).Valor.Should().Be(1,
            "23:30 de ontem em SP conta ontem, não hoje UTC");
        s.NovosUsuariosPorDia[^1].Valor.Should().Be(0);
        s.EpisodiosPorDia[^1].Valor.Should().Be(1);
        s.AcionamentosPorDia[^1].Valor.Should().Be(1, "dois canais, um acionamento");
        var email = s.EntregasFalhasPorCanal.Single(c => c.Canal == "email");
        email.Entregas[^1].Valor.Should().Be(1);
        var whatsapp = s.EntregasFalhasPorCanal.Single(c => c.Canal == "whatsapp");
        whatsapp.Falhas[^1].Valor.Should().Be(1);
        s.EntregasFalhasPorCanal.Should().HaveCount(4, "canal sem tentativa aparece zerado");

        var padrao = await _metricas.SeriesHistoricasAsync(999);
        padrao.Data!.PeriodoDias.Should().Be(30, "período inválido cai no padrão");
        padrao.Data.CheckinsPorDia.Should().HaveCount(30);
    }

    [Fact]
    public async Task EpisodiosPorEstado_UltimoPorUsuarioEEntregas7Dias()
    {
        var hoje = HojeSp;
        var a = await InserirUsuarioAsync("Gabi", "gabi@teste.com",
            DateTimeOffset.UtcNow.AddDays(-30));
        var b = await InserirUsuarioAsync("Heitor", "heitor@teste.com",
            DateTimeOffset.UtcNow.AddDays(-30));
        // Episódio antigo disparado + mais recente cancelado: não conta.
        await InserirNotificacaoAsync(a, hoje.AddDays(-10), "episodio", "nenhum",
            "disparado", DateTimeOffset.UtcNow.AddDays(-8));
        await InserirNotificacaoAsync(a, hoje.AddDays(-2), "episodio", "nenhum",
            "cancelado", DateTimeOffset.UtcNow.AddHours(-2));
        await InserirNotificacaoAsync(b, hoje.AddDays(-3), "episodio", "nenhum",
            "aguardando_resposta", DateTimeOffset.UtcNow.AddHours(-1));
        await InserirNotificacaoAsync(b, hoje.AddDays(-3), "acionamento", "sms",
            "enviado", DateTimeOffset.UtcNow.AddHours(-1));
        await InserirNotificacaoAsync(b, hoje.AddDays(-3), "acionamento", "email",
            "falhou", DateTimeOffset.UtcNow.AddHours(-1));

        var estados = await _metricas.EpisodiosPorEstadoAsync();
        estados.Success.Should().BeTrue(estados.MessageErro);
        estados.Data!.AguardandoJanela.Should().Be(1);
        estados.Data.Acionados.Should().Be(0, "episódio antigo encerrado não infla");
        estados.Data.SuspensosPorHeartbeat.Should().Be(0);

        var entregas = await _metricas.EntregasFalhasPorCanal7DiasAsync();
        entregas.Data!.Single(c => c.Canal == "sms").Entregas.Should().Be(1);
        entregas.Data!.Single(c => c.Canal == "email").Falhas.Should().Be(1);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static DateTimeOffset InstanteSp(DateOnly dia, int hora, int minuto = 0)
    {
        var local = dia.ToDateTime(new TimeOnly(hora, minuto), DateTimeKind.Unspecified);
        // Npgsql só aceita DateTimeOffset em UTC para timestamptz.
        return new DateTimeOffset(local, FusoSp.GetUtcOffset(local)).ToUniversalTime();
    }

    private async Task<Guid> InserirUsuarioAsync(
        string nome, string email, DateTimeOffset criadoEm,
        string contatoNome = "", string contatoEmail = "", string contatoWhatsapp = "")
    {
        var id = Guid.NewGuid();
        await ExecutarAsync("""
            INSERT INTO usuarios (id, nome, email, whatsapp, senha_hash,
                contato_emergencia_nome, contato_emergencia_email,
                contato_emergencia_whatsapp, criado_em, atualizado_em)
            VALUES (@id, @nome, @email, '11999999999', 'hash',
                @cn, @ce, @cw, @criado, NOW())
            """,
            ("@id", id), ("@nome", nome), ("@email", email),
            ("@cn", contatoNome), ("@ce", contatoEmail), ("@cw", contatoWhatsapp),
            ("@criado", criadoEm));
        return id;
    }

    private Task InserirCheckinAsync(Guid usuarioId, DateOnly data) =>
        ExecutarAsync("""
            INSERT INTO checkins (id, usuario_id, data, latitude, longitude,
                identificacao_aparelho, sincronizado, criado_em)
            VALUES (@id, @u, @data, 0, 0, 'device', false, NOW())
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId),
            ("@data", data.ToDateTime(TimeOnly.MinValue).Date));

    private Task InserirHeartbeatAsync(Guid usuarioId, DateTimeOffset recebidoEm) =>
        ExecutarAsync("""
            INSERT INTO heartbeats (id, usuario_id, recebido_em, criado_em)
            VALUES (@id, @u, @recebido, NOW())
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId), ("@recebido", recebidoEm));

    private Task InserirNotificacaoAsync(
        Guid usuarioId, DateOnly d, string tipo, string canal, string status,
        DateTimeOffset criadoEm) =>
        ExecutarAsync("""
            INSERT INTO notificacoes_emergencia (id, usuario_id, data_ultimo_checkin,
                tipo, canal, tentativa, destino, status, criado_em, atualizado_em)
            VALUES (@id, @u, @d, @tipo, @canal, 1, NULL, @status, @criado, NOW())
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId),
            ("@d", d.ToDateTime(TimeOnly.MinValue).Date),
            ("@tipo", tipo), ("@canal", canal), ("@status", status),
            ("@criado", criadoEm));

    private async Task ExecutarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        using var conn = _factory.Create();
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

/// <summary>Container PostgreSQL único da classe, schema criado uma vez.</summary>
public sealed class AdminDashboard82Fixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    public AdminConnectionFactory Factory { get; private set; } = null!;
    public AdminUsuariosQueryService Usuarios { get; private set; } = null!;
    public AdminMetricasQueryService Metricas { get; private set; } = null!;

    public AdminDashboard82Fixture()
    {
        var dockerEndpoint = Environment.GetEnvironmentVariable("DOCKER_HOST")
            ?? "tcp://localhost:2375";
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDockerEndpoint(dockerEndpoint)
            .WithDatabase("provavida_admin_82_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Factory = new AdminConnectionFactory(_postgres.GetConnectionString());
        Usuarios = new AdminUsuariosQueryService(Factory);
        Metricas = new AdminMetricasQueryService(Factory);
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
            CREATE TABLE notificacoes_emergencia (
                id UUID PRIMARY KEY,
                usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
                data_ultimo_checkin DATE NOT NULL, tipo VARCHAR(20) NOT NULL,
                canal VARCHAR(20) NOT NULL, tentativa INT NOT NULL DEFAULT 1,
                destino VARCHAR(200) NULL, status VARCHAR(30) NOT NULL,
                janela_expira_em TIMESTAMPTZ NULL, proxima_tentativa_em TIMESTAMPTZ NULL,
                provedor_id VARCHAR(200) NULL, erro TEXT NULL,
                criado_em TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                atualizado_em TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                CONSTRAINT uq_notificacao UNIQUE (usuario_id, data_ultimo_checkin, tipo, canal, tentativa));
            """;
        cmd.ExecuteNonQuery();
        await Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _postgres.StopAsync();
}
