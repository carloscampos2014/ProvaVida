using FluentAssertions;
using ProvaVida.Admin.Infrastructure;
using ProvaVida.Admin.Infrastructure.Queries;
using Testcontainers.PostgreSql;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Integração da 8.5 (RF-805.4): testes recentes lidos de
/// <c>testes_envio_admin</c> (V007), mais recentes primeiro, destino já
/// mascarado; tabela ausente devolve vazio. PostgreSQL real.
/// </summary>
[Trait("Category", "Integration")]
public class AdminTestesEnvio85IntegrationTests
    : IClassFixture<AdminTestesEnvio85Fixture>, IAsyncLifetime
{
    private readonly AdminTestesEnvio85Fixture _fixture;
    private AdminTestesEnvioQueryService _query => _fixture.Query;

    public AdminTestesEnvio85IntegrationTests(AdminTestesEnvio85Fixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync() =>
        await ExecutarAsync("DELETE FROM testes_envio_admin;");

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListarRecentes_OrdemLimiteEMascara()
    {
        var t0 = new DateTimeOffset(2027, 1, 1, 21, 0, 0, TimeSpan.Zero);
        await InserirAsync("email", "c***@teste.com", "enviado", t0);
        await InserirAsync("sms", "(11) *****-7777", "falhou",
            t0.AddMinutes(5), erro: "Twilio recusou");
        await InserirAsync("whatsapp", "(11) *****-7777", "desativado",
            t0.AddMinutes(10),
            erro: "Canal de WhatsApp desativado: faltam " +
                  "TWILIO_WHATSAPP_TEMPLATE_TESTE.");

        var recentes = await _query.ListarRecentesAsync(limite: 2);

        recentes.Success.Should().BeTrue(recentes.MessageErro);
        recentes.Data!.Select(r => r.Canal)
            .Should().Equal("whatsapp", "sms");
        recentes.Data.Should().OnlyContain(
            r => r.DestinoMascarado.Contains("***"));
        recentes.Data[0].Erro.Should()
            .Contain("TWILIO_WHATSAPP_TEMPLATE_TESTE");
        recentes.Data[1].Erro.Should().Be("Twilio recusou");
    }

    [Fact]
    public async Task ListarRecentes_Vazio()
    {
        var recentes = await _query.ListarRecentesAsync();
        recentes.Success.Should().BeTrue(recentes.MessageErro);
        recentes.Data.Should().BeEmpty();
    }

    private Task InserirAsync(
        string canal, string destinoMascarado, string status,
        DateTimeOffset criadoEm, string? erro = null) =>
        ExecutarAsync("""
            INSERT INTO testes_envio_admin (id, canal, destino_mascarado,
                status, provedor_id, erro, criado_em)
            VALUES (@id, @canal, @destino, @status, NULL, @erro, @criado)
            """,
            ("@id", Guid.NewGuid()), ("@canal", canal),
            ("@destino", destinoMascarado), ("@status", status),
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

/// <summary>Container PostgreSQL único da classe, schema mínimo da 8.5.</summary>
public sealed class AdminTestesEnvio85Fixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;

    public AdminConnectionFactory Factory { get; private set; } = null!;
    public AdminTestesEnvioQueryService Query { get; private set; } = null!;

    public AdminTestesEnvio85Fixture()
    {
        var dockerEndpoint = Environment.GetEnvironmentVariable("DOCKER_HOST")
            ?? "tcp://localhost:2375";
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDockerEndpoint(dockerEndpoint)
            .WithDatabase("provavida_admin_85_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Factory = new AdminConnectionFactory(_postgres.GetConnectionString());
        Query = new AdminTestesEnvioQueryService(Factory);
        using var conn = Factory.Create();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE testes_envio_admin (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                canal VARCHAR(20) NOT NULL,
                destino_mascarado VARCHAR(200) NOT NULL,
                status VARCHAR(30) NOT NULL,
                provedor_id VARCHAR(200) NULL,
                erro TEXT NULL,
                criado_em TIMESTAMPTZ NOT NULL DEFAULT NOW());
            """;
        cmd.ExecuteNonQuery();
        await Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _postgres.StopAsync();
}
