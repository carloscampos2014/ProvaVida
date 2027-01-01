using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Npgsql;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure;
using ProvaVida.Api.Infrastructure.Repositories;
using ProvaVida.Shared.Entities;
using Testcontainers.PostgreSql;
using Xunit;

namespace ProvaVida.Api.IntegrationTests;

/// <summary>
/// Integração da task 7.5: migration V006, unicidade por episódio
/// segurando duplicidade, consultas de detecção/janela/retorno e
/// cascade na exclusão da conta. PostgreSQL real via Testcontainers,
/// mesmo padrão dos demais testes de repositório.
/// </summary>
[Trait("Category", "Integration")]
public class NotificacoesEmergenciaRepositoryIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;
    private PostgresConnectionFactory _factory = null!;
    private PostgresEpisodiosEmergenciaRepository _repo = null!;

    // Detecção de quarta 2026-12-30 20h50 SP; D = segunda 2026-12-28.
    private static readonly DateTimeOffset Deteccao =
        new(2026, 12, 30, 23, 50, 0, TimeSpan.Zero);
    private static readonly DateOnly D = new(2026, 12, 28);

    public NotificacoesEmergenciaRepositoryIntegrationTests()
    {
        var dockerEndpoint = Environment.GetEnvironmentVariable("DOCKER_HOST")
            ?? "tcp://localhost:2375";

        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDockerEndpoint(dockerEndpoint)
            .WithDatabase("provavida_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();
    }

    /// <summary>Inicializa o container e executa as migrations (incl. V006).</summary>
    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _factory = new PostgresConnectionFactory(_postgres.GetConnectionString());
        _repo = new PostgresEpisodiosEmergenciaRepository(_factory);
        await ExecutarMigrationsAsync();
    }

    /// <summary>Para o container após os testes.</summary>
    public async Task DisposeAsync()
    {
        await _postgres.StopAsync();
    }

    [Fact]
    public async Task Tentativa_MesmaChave_DuplicidadeSeguradaPelaUnicidade()
    {
        var usuario = await CriarUsuarioAsync();
        var tentativa = new TentativaEmergencia(
            usuario.Id, D, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1, "joao@example.com", Deteccao);

        var primeira = await _repo.TentarRegistrarTentativaAsync(tentativa);
        var segunda = await _repo.TentarRegistrarTentativaAsync(tentativa);

        primeira.Should().BeTrue();
        segunda.Should().BeFalse("a unicidade por episódio é a trava (RF-704.3)");
    }

    [Fact]
    public async Task Estado_TransicaoAtualizaMesmaLinha()
    {
        var usuario = await CriarUsuarioAsync();

        await _repo.SalvarEstadoAsync(
            usuario.Id, D, EstadosEpisodioEmergencia.HeartbeatAtivo,
            null, null, Deteccao);
        await _repo.SalvarEstadoAsync(
            usuario.Id, D, EstadosEpisodioEmergencia.AguardandoResposta,
            Deteccao.AddHours(6), null, Deteccao.AddDays(1));

        var expiradas = await _repo.ListarJanelasExpiradasAsync(Deteccao.AddDays(2));
        expiradas.Should().ContainSingle(c =>
            c.UsuarioId == usuario.Id
            && c.Estado == EstadosEpisodioEmergencia.AguardandoResposta
            && c.JanelaExpiraEm == Deteccao.AddHours(6));
    }

    [Fact]
    public async Task Deteccao_ElegivelAnteontem_ForaOntemEDisparadoComEntrega()
    {
        var elegivel = await CriarUsuarioAsync();
        await CriarCheckinAsync(elegivel.Id, D);

        var checkinOntem = await CriarUsuarioAsync();
        await CriarCheckinAsync(checkinOntem.Id, new DateOnly(2026, 12, 29));

        var jaAcionado = await CriarUsuarioAsync();
        await CriarCheckinAsync(jaAcionado.Id, D);
        await _repo.SalvarEstadoAsync(
            jaAcionado.Id, D, EstadosEpisodioEmergencia.Disparado,
            null, null, Deteccao);
        await RegistrarTentativaAsync(
            jaAcionado.Id, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1,
            StatusTentativaEmergencia.Enviado);

        var semEntrega = await CriarUsuarioAsync();
        await CriarCheckinAsync(semEntrega.Id, D);
        await _repo.SalvarEstadoAsync(
            semEntrega.Id, D, EstadosEpisodioEmergencia.Disparado,
            null, null, Deteccao);
        await RegistrarTentativaAsync(
            semEntrega.Id, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1,
            StatusTentativaEmergencia.Falhou);

        var candidatos = await _repo.ListarCandidatosDeteccaoAsync(
            new DateOnly(2026, 12, 28), Deteccao);

        candidatos.Select(c => c.UsuarioId).Should().Contain(elegivel.Id);
        candidatos.Select(c => c.UsuarioId).Should().NotContain(checkinOntem.Id);
        candidatos.Select(c => c.UsuarioId).Should().NotContain(jaAcionado.Id);
        // Sem entrega volta para repetição (RF-704.2).
        candidatos.Select(c => c.UsuarioId).Should().Contain(semEntrega.Id);
        candidatos.Single(c => c.UsuarioId == elegivel.Id)
            .DataUltimoCheckin.Should().Be(D);
    }

    [Fact]
    public async Task Deteccao_NuncaFezCheckin_SoComConta48h()
    {
        var contaNova = await CriarUsuarioAsync(criadoEm: Deteccao.AddHours(-10));
        var contaVelha = await CriarUsuarioAsync(criadoEm: Deteccao.AddHours(-72));

        var candidatos = await _repo.ListarCandidatosDeteccaoAsync(
            new DateOnly(2026, 12, 28), Deteccao);

        candidatos.Select(c => c.UsuarioId).Should().NotContain(contaNova.Id);
        candidatos.Select(c => c.UsuarioId).Should().Contain(contaVelha.Id);
    }

    [Fact]
    public async Task RetornoPendente_SoComEntregaEUsuarioDeVolta()
    {
        var usuario = await CriarUsuarioAsync();
        await CriarCheckinAsync(usuario.Id, D);
        await _repo.SalvarEstadoAsync(
            usuario.Id, D, EstadosEpisodioEmergencia.Disparado,
            null, null, Deteccao);
        await RegistrarTentativaAsync(
            usuario.Id, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.WhatsApp, 1,
            StatusTentativaEmergencia.Enviado);

        // Ainda sem check-in novo: nenhum retorno devido.
        (await _repo.ObterRetornoPendenteAsync(usuario.Id)).Should().BeNull();

        await CriarCheckinAsync(usuario.Id, new DateOnly(2026, 12, 31));
        var pendente = await _repo.ObterRetornoPendenteAsync(usuario.Id);

        pendente.Should().NotBeNull();
        pendente!.CanaisEntregues.Should().ContainSingle()
            .Which.Should().Be(CanaisNotificacaoEmergencia.WhatsApp);

        // Retorno entregue sai da pendência (uma vez por episódio).
        await RegistrarTentativaAsync(
            usuario.Id, TiposNotificacaoEmergencia.Retorno,
            CanaisNotificacaoEmergencia.WhatsApp, 1,
            StatusTentativaEmergencia.Enviado);
        (await _repo.ObterRetornoPendenteAsync(usuario.Id)).Should().BeNull();
    }

    [Fact]
    public async Task ExcluirConta_CascadeApagaNotificacoes()
    {
        var usuario = await CriarUsuarioAsync();
        await _repo.SalvarEstadoAsync(
            usuario.Id, D, EstadosEpisodioEmergencia.Disparado,
            null, null, Deteccao);
        await RegistrarTentativaAsync(
            usuario.Id, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1,
            StatusTentativaEmergencia.Enviado);

        var usuarioRepo = new PostgresUsuarioRepository(_factory);
        var exclusao = await usuarioRepo.DeleteAsync(usuario.Id);
        exclusao.Success.Should().BeTrue(because: exclusao.MessageErro);

        await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM notificacoes_emergencia WHERE usuario_id = @id",
            conn);
        cmd.Parameters.AddWithValue("id", usuario.Id);
        var restantes = (long)(await cmd.ExecuteScalarAsync())!;
        restantes.Should().Be(0);
    }

    [Fact]
    public async Task UltimaDeteccao_RegistraERecupera()
    {
        (await _repo.ObterUltimaDeteccaoAsync()).Should().BeNull();

        await _repo.RegistrarDeteccaoAsync(new DateOnly(2026, 12, 30), Deteccao);

        (await _repo.ObterUltimaDeteccaoAsync())
            .Should().Be(new DateOnly(2026, 12, 30));
    }

    // ── Histórico consultável (task 7.6) ─────────────────────────────────

    [Fact]
    public async Task Historico_PorUsuario_IsolaEDevolveCamposCompletos()
    {
        var usuario = await CriarUsuarioAsync();
        var outro = await CriarUsuarioAsync();
        await SemearEpisodioAcionadoAsync(usuario.Id);
        await SemearEpisodioAcionadoAsync(outro.Id);

        var historico = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia { UsuarioId = usuario.Id });

        historico.Should().OnlyContain(r => r.UsuarioId == usuario.Id);
        historico.Should().HaveCount(4); // estado + aviso + 2 acionamentos

        var acionamentoEmail = historico.Single(r =>
            r.Tipo == TiposNotificacaoEmergencia.Acionamento
            && r.Canal == CanaisNotificacaoEmergencia.Email);
        acionamentoEmail.UsuarioNome.Should().Be("Maria Teste");
        acionamentoEmail.DataUltimoCheckin.Should().Be(D);
        acionamentoEmail.Tentativa.Should().Be(1);
        acionamentoEmail.Status.Should().Be(StatusTentativaEmergencia.Enviado);
        acionamentoEmail.ProvedorId.Should().Be("provedor-email-1");
        acionamentoEmail.Erro.Should().BeNull();
        acionamentoEmail.CriadoEm.Should().Be(Deteccao.AddHours(6));
        // Destino integral não sai na consulta: só a máscara.
        acionamentoEmail.DestinoMascarado.Should().Be("j***@teste.com");

        var acionamentoWhats = historico.Single(r =>
            r.Tipo == TiposNotificacaoEmergencia.Acionamento
            && r.Canal == CanaisNotificacaoEmergencia.WhatsApp);
        acionamentoWhats.Status.Should().Be(StatusTentativaEmergencia.Falhou);
        acionamentoWhats.Erro.Should().Be("numero sem WhatsApp");
        acionamentoWhats.DestinoMascarado.Should().Be("(11) *****-8888");

        var estado = historico.Single(r =>
            r.Tipo == TiposNotificacaoEmergencia.Episodio);
        estado.Status.Should().Be(EstadosEpisodioEmergencia.Disparado);
        estado.Canal.Should().Be(CanaisNotificacaoEmergencia.Nenhum);
        estado.DestinoMascarado.Should().BeNull();
    }

    [Fact]
    public async Task Historico_PorPeriodoEpisodioEEstado_Filtra()
    {
        var disparado = await CriarUsuarioAsync();
        await SemearEpisodioAcionadoAsync(disparado.Id);

        var suspenso = await CriarUsuarioAsync();
        await _repo.SalvarEstadoAsync(
            suspenso.Id, D, EstadosEpisodioEmergencia.HeartbeatAtivo,
            null, null, Deteccao.AddDays(2));

        // Período: só o que nasceu no dia da detecção (aviso + estado).
        var doDia = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia
            {
                UsuarioId = disparado.Id,
                De = Deteccao.AddHours(-1),
                Ate = Deteccao.AddHours(1),
            });
        doDia.Should().HaveCount(2);
        doDia.Should().OnlyContain(r => r.CriadoEm == Deteccao);

        // Episódio (D) de outro dia: vazio, sem erro.
        var outroEpisodio = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia
            {
                UsuarioId = disparado.Id,
                DataUltimoCheckin = D.AddDays(-7),
            });
        outroEpisodio.Should().BeEmpty();

        // Estado: episódio inteiro de quem está suspenso, nada do outro.
        var suspensos = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia
            {
                Estado = EstadosEpisodioEmergencia.HeartbeatAtivo,
            });
        suspensos.Should().ContainSingle(r => r.UsuarioId == suspenso.Id);
        suspensos.Should().NotContain(r => r.UsuarioId == disparado.Id);
    }

    [Fact]
    public async Task Historico_OrdemRecentePrimeiroEPaginacao()
    {
        var usuario = await CriarUsuarioAsync();
        await SemearEpisodioAcionadoAsync(usuario.Id);

        var tudo = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia { UsuarioId = usuario.Id });
        tudo.Select(r => r.CriadoEm).Should()
            .BeInDescendingOrder("histórico abre pelo mais recente");

        var primeiraPagina = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia
            {
                UsuarioId = usuario.Id,
                Limite = 2,
            });
        var segundaPagina = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia
            {
                UsuarioId = usuario.Id,
                Limite = 2,
                Deslocamento = 2,
            });

        primeiraPagina.Should().HaveCount(2);
        segundaPagina.Should().HaveCount(2);
        primeiraPagina.Concat(segundaPagina)
            .Select(r => (r.Tipo, r.Canal))
            .Should().Equal(tudo.Select(r => (r.Tipo, r.Canal)));
    }

    [Fact]
    public async Task Historico_SemRegistros_Vazio()
    {
        var usuario = await CriarUsuarioAsync();

        var historico = await _repo.ListarAsync(
            new FiltroHistoricoNotificacoesEmergencia { UsuarioId = usuario.Id });

        historico.Should().BeEmpty();
    }

    // Episódio completo: estado disparado + aviso ao usuário na
    // detecção + acionamento (e-mail enviado, WhatsApp falhou) 6h depois.
    private async Task SemearEpisodioAcionadoAsync(Guid usuarioId)
    {
        await _repo.SalvarEstadoAsync(
            usuarioId, D, EstadosEpisodioEmergencia.Disparado,
            null, null, Deteccao);
        await RegistrarTentativaAsync(
            usuarioId, TiposNotificacaoEmergencia.AvisoUsuario,
            CanaisNotificacaoEmergencia.Email, 1, "maria@teste.com",
            StatusTentativaEmergencia.Enviado, null, null, Deteccao);
        await RegistrarTentativaAsync(
            usuarioId, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1, "joao@teste.com",
            StatusTentativaEmergencia.Enviado, "provedor-email-1", null,
            Deteccao.AddHours(6));
        await RegistrarTentativaAsync(
            usuarioId, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.WhatsApp, 1, "11988888888",
            StatusTentativaEmergencia.Falhou, null, "numero sem WhatsApp",
            Deteccao.AddHours(6));
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private async Task<Usuario> CriarUsuarioAsync(DateTimeOffset? criadoEm = null)
    {
        var usuario = new Usuario
        {
            Id = Guid.NewGuid(),
            Nome = "Maria Teste",
            Email = $"maria_{Guid.NewGuid():N}@teste.com",
            Whatsapp = "11999999999",
            SenhaHash = new string('a', 64),
            ContatoEmergenciaNome = "João Teste",
            ContatoEmergenciaEmail = "joao@teste.com",
            ContatoEmergenciaWhatsapp = "11988888888",
            CriadoEm = criadoEm ?? Deteccao.AddDays(-30),
            AtualizadoEm = criadoEm ?? Deteccao.AddDays(-30),
        };
        var repo = new PostgresUsuarioRepository(_factory);
        var resultado = await repo.UpsertAsync(usuario);
        resultado.Success.Should().BeTrue(because: resultado.MessageErro);
        return usuario;
    }

    private async Task CriarCheckinAsync(Guid usuarioId, DateOnly data)
    {
        var repo = new PostgresCheckinRepository(_factory);
        var resultado = await repo.UpsertAsync(new Checkin
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuarioId,
            Data = data,
            Latitude = -23.5505,
            Longitude = -46.6333,
            IdentificacaoAparelho = $"device-{Guid.NewGuid():N}",
            Sincronizado = true,
            CriadoEm = Deteccao,
        });
        resultado.Success.Should().BeTrue(because: resultado.MessageErro);
    }

    private async Task RegistrarTentativaAsync(
        Guid usuarioId, string tipo, string canal, int tentativa, string status)
    {
        var registrou = await _repo.TentarRegistrarTentativaAsync(
            new TentativaEmergencia(
                usuarioId, D, tipo, canal, tentativa, "destino@teste.com", Deteccao));
        registrou.Should().BeTrue();
        await _repo.AtualizarTentativaAsync(
            usuarioId, D, tipo, canal, tentativa, status, "provedor-1", null, Deteccao);
    }

    private async Task RegistrarTentativaAsync(
        Guid usuarioId, string tipo, string canal, int tentativa,
        string destino, string status, string? provedorId, string? erro,
        DateTimeOffset quando)
    {
        var registrou = await _repo.TentarRegistrarTentativaAsync(
            new TentativaEmergencia(
                usuarioId, D, tipo, canal, tentativa, destino, quando));
        registrou.Should().BeTrue();
        await _repo.AtualizarTentativaAsync(
            usuarioId, D, tipo, canal, tentativa, status, provedorId, erro,
            quando);
    }

    private async Task ExecutarMigrationsAsync()
    {
        using var conn = _factory.Create();
        conn.Open();

        var assembly = typeof(PostgresConnectionFactory).Assembly;
        var migrationScripts = assembly
            .GetManifestResourceNames()
            .Where(n => n.EndsWith(".sql"))
            .OrderBy(n => n)
            .ToList();

        foreach (var resourceName in migrationScripts)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new System.IO.StreamReader(stream);
            var sql = await reader.ReadToEndAsync();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
