using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Infrastructure;
using ProvaVida.Admin.Infrastructure.Queries;
using Testcontainers.PostgreSql;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Integração da 8.3 (RF-803): histórico com filtros combinados, ordem
/// determinística, episódio inteiro ao filtrar por estado, máscara,
/// paginação e vazio, contra PostgreSQL real.
/// </summary>
[Trait("Category", "Integration")]
public class AdminNotificacoes83IntegrationTests
    : IClassFixture<AdminNotificacoes83Fixture>, IAsyncLifetime
{
    private readonly AdminNotificacoes83Fixture _fixture;
    private AdminNotificacoesQueryService _query => _fixture.Query;

    public AdminNotificacoes83IntegrationTests(AdminNotificacoes83Fixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync() => await ExecutarAsync(
        "DELETE FROM notificacoes_emergencia; DELETE FROM usuarios;");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Listar_FiltrosCombinadosOrdemMascaraEEpisodioInteiro()
    {
        var d = new DateOnly(2027, 1, 1);
        var ana = await InserirUsuarioAsync("Ana", "ana@teste.com");
        var beto = await InserirUsuarioAsync("Beto", "beto@teste.com");
        var t0 = new DateTimeOffset(2027, 1, 4, 5, 50, 0, TimeSpan.Zero);

        // Episódio disparado da Ana: estado + 2 tentativas no mesmo
        // instante (paralelo) — desempate por tipo/canal/tentativa.
        await InserirAsync(ana, d, "episodio", "nenhum", 1, null, "disparado", t0);
        await InserirAsync(ana, d, "acionamento", "whatsapp", 1,
            "+5511988887777", "enviado", t0, provedorId: "SM1");
        await InserirAsync(ana, d, "acionamento", "email", 1,
            "mae@teste.com", "falhou", t0, erro: "SMTP recusou");
        // Episódio cancelado do Beto, mais recente.
        await InserirAsync(beto, d, "episodio", "nenhum", 1, null, "cancelado",
            t0.AddHours(2));

        var tudo = await _query.ListarAsync(new FiltroNotificacoesAdmin());
        tudo.Success.Should().BeTrue(tudo.MessageErro);
        tudo.Data!.Total.Should().Be(4);
        tudo.Data.Itens[0].UsuarioNome.Should().Be("Beto");
        // Mesmo instante: acionamento/email, acionamento/whatsapp, episodio.
        tudo.Data.Itens.Skip(1).Select(i => (i.Tipo, i.Canal)).Should().Equal(
            ("acionamento", "email"), ("acionamento", "whatsapp"),
            ("episodio", "nenhum"));
        tudo.Data.Itens.Should().OnlyContain(i =>
            i.DestinoMascarado == null || i.DestinoMascarado.Contains("***"));
        tudo.Data.Itens.Single(i => i.Canal == "email").Erro
            .Should().Be("SMTP recusou");
        tudo.Data.Itens.Single(i => i.Canal == "whatsapp").ProvedorId
            .Should().Be("SM1");

        // Estado traz o episódio inteiro, não só a linha de estado.
        var disparados = await _query.ListarAsync(
            new FiltroNotificacoesAdmin { Estado = "disparado" });
        disparados.Data!.Total.Should().Be(3);
        disparados.Data.Itens.Should().OnlyContain(i => i.UsuarioId == ana);

        // Combinado: usuário + período + D.
        var combinado = await _query.ListarAsync(new FiltroNotificacoesAdmin
        {
            UsuarioId = ana,
            De = t0.AddMinutes(-1),
            Ate = t0.AddMinutes(1),
            DataUltimoCheckin = d,
        });
        combinado.Data!.Total.Should().Be(3);

        var foraDoPeriodo = await _query.ListarAsync(new FiltroNotificacoesAdmin
        {
            De = t0.AddDays(1),
        });
        foraDoPeriodo.Data!.Total.Should().Be(0);
        foraDoPeriodo.Data.Itens.Should().BeEmpty();
    }

    [Fact]
    public async Task Listar_PaginacaoEEstadoInvalidoFalha()
    {
        var d = new DateOnly(2027, 1, 1);
        var ana = await InserirUsuarioAsync("Ana", "ana@teste.com");
        var t0 = new DateTimeOffset(2027, 1, 4, 5, 50, 0, TimeSpan.Zero);
        for (var i = 0; i < 3; i++)
            await InserirAsync(ana, d.AddDays(-i), "episodio", "nenhum", 1,
                null, "cancelado", t0.AddHours(i));

        var pagina2 = await _query.ListarAsync(
            new FiltroNotificacoesAdmin { Pagina = 2, TamanhoPagina = 2 });
        pagina2.Data!.Total.Should().Be(3);
        pagina2.Data.Itens.Should().ContainSingle();
        pagina2.Data.TotalPaginas.Should().Be(2);

        var invalido = await _query.ListarAsync(
            new FiltroNotificacoesAdmin { Estado = "inexistente" });
        invalido.Success.Should().BeFalse();
    }

    private async Task<Guid> InserirUsuarioAsync(string nome, string email)
    {
        var id = Guid.NewGuid();
        await ExecutarAsync("""
            INSERT INTO usuarios (id, nome, email, whatsapp, senha_hash)
            VALUES (@id, @nome, @email, '11999999999', 'hash')
            """, ("@id", id), ("@nome", nome), ("@email", email));
        return id;
    }

    private Task InserirAsync(
        Guid usuarioId, DateOnly d, string tipo, string canal, int tentativa,
        string? destino, string status, DateTimeOffset criadoEm,
        string? provedorId = null, string? erro = null) =>
        ExecutarAsync("""
            INSERT INTO notificacoes_emergencia (id, usuario_id,
                data_ultimo_checkin, tipo, canal, tentativa, destino, status,
                provedor_id, erro, criado_em, atualizado_em)
            VALUES (@id, @u, @d, @tipo, @canal, @tentativa, @destino, @status,
                @provedor, @erro, @criado, @criado)
            """,
            ("@id", Guid.NewGuid()), ("@u", usuarioId),
            ("@d", d.ToDateTime(TimeOnly.MinValue).Date),
            ("@tipo", tipo), ("@canal", canal), ("@tentativa", tentativa),
            ("@destino", (object?)destino ?? DBNull.Value),
            ("@status", status),
            ("@provedor", (object?)provedorId ?? DBNull.Value),
            ("@erro", (object?)erro ?? DBNull.Value),
            ("@criado", criadoEm));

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

/// <summary>Container PostgreSQL único da classe, schema mínimo da 8.3.</summary>
public sealed class AdminNotificacoes83Fixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    public AdminConnectionFactory Factory { get; private set; } = null!;
    public AdminNotificacoesQueryService Query { get; private set; } = null!;

    public AdminNotificacoes83Fixture()
    {
        var dockerEndpoint = Environment.GetEnvironmentVariable("DOCKER_HOST")
            ?? "tcp://localhost:2375";
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDockerEndpoint(dockerEndpoint)
            .WithDatabase("provavida_admin_83_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Factory = new AdminConnectionFactory(_postgres.GetConnectionString());
        Query = new AdminNotificacoesQueryService(Factory);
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
