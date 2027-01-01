using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 7.5 (worker de episódios) com relógio falso e fakes
/// dos quatro canais: nenhum envio real (RF-708.4). Datas
/// determinísticas: último check-in segunda 2026-12-28, detecção
/// quarta 2026-12-30 20h50 SP (23h50 UTC), janela expirando quinta
/// ~02h50 SP.
/// </summary>
public class EpisodiosEmergenciaServiceTests
{
    private static readonly DateOnly D = new(2026, 12, 28);
    private static readonly DateTimeOffset Deteccao =
        new(2026, 12, 30, 23, 50, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expiracao =
        new(2026, 12, 31, 5, 50, 0, TimeSpan.Zero);

    // ── Fakes ────────────────────────────────────────────────────────────

    private sealed class RelogioFake : TimeProvider
    {
        public DateTimeOffset Agora { get; set; }
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private sealed class RepositorioFake : IEpisodiosEmergenciaRepository
    {
        public List<CandidatoEpisodioEmergencia> CandidatosDeteccao { get; } = new();
        public List<CandidatoEpisodioEmergencia> JanelasExpiradas { get; } = new();
        public List<CandidatoEpisodioEmergencia> RetriesLigacao { get; } = new();
        public List<CandidatoEpisodioEmergencia> RetornosPendentes { get; } = new();
        public CandidatoEpisodioEmergencia? RetornoPendente { get; set; }
        public DateOnly? UltimaDeteccao { get; set; }
        public DateTimeOffset? ProximoPendente { get; set; }

        public List<(Guid UsuarioId, string Estado, DateTimeOffset? Janela,
            DateTimeOffset? Proxima)> EstadosSalvos { get; } = new();

        public Dictionary<(Guid, DateOnly, string, string, int),
            (string Status, string? ProvedorId, string? Erro)> Tentativas { get; } = new();

        public Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarCandidatosDeteccaoAsync(
            DateOnly dataLimite, DateTimeOffset agora, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CandidatoEpisodioEmergencia>>(CandidatosDeteccao);

        public Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarJanelasExpiradasAsync(
            DateTimeOffset agora, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CandidatoEpisodioEmergencia>>(JanelasExpiradas);

        public Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarRetriesLigacaoAsync(
            DateTimeOffset agora, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CandidatoEpisodioEmergencia>>(RetriesLigacao);

        public Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarRetornosPendentesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CandidatoEpisodioEmergencia>>(RetornosPendentes);

        public Task<CandidatoEpisodioEmergencia?> ObterRetornoPendenteAsync(
            Guid usuarioId, CancellationToken cancellationToken = default) =>
            Task.FromResult(RetornoPendente);

        public Task SalvarEstadoAsync(
            Guid usuarioId, DateOnly dataUltimoCheckin, string estado,
            DateTimeOffset? janelaExpiraEm, DateTimeOffset? proximaTentativaEm,
            DateTimeOffset agora, CancellationToken cancellationToken = default)
        {
            EstadosSalvos.Add((usuarioId, estado, janelaExpiraEm, proximaTentativaEm));
            return Task.CompletedTask;
        }

        public Task<bool> TentarRegistrarTentativaAsync(
            TentativaEmergencia tentativa, CancellationToken cancellationToken = default)
        {
            var chave = (tentativa.UsuarioId, tentativa.DataUltimoCheckin,
                tentativa.Tipo, tentativa.Canal, tentativa.Tentativa);
            if (Tentativas.ContainsKey(chave))
                return Task.FromResult(false);
            Tentativas[chave] = (StatusTentativaEmergencia.Tentando, null, null);
            return Task.FromResult(true);
        }

        public Task AtualizarTentativaAsync(
            Guid usuarioId, DateOnly dataUltimoCheckin, string tipo, string canal,
            int tentativa, string status, string? provedorId, string? erro,
            DateTimeOffset agora, CancellationToken cancellationToken = default)
        {
            Tentativas[(usuarioId, dataUltimoCheckin, tipo, canal, tentativa)] =
                (status, provedorId, erro);
            return Task.CompletedTask;
        }

        public Task<DateTimeOffset?> ObterProximoEventoPendenteAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ProximoPendente);

        public Task<DateOnly?> ObterUltimaDeteccaoAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(UltimaDeteccao);

        public Task RegistrarDeteccaoAsync(
            DateOnly data, DateTimeOffset agora, CancellationToken cancellationToken = default)
        {
            UltimaDeteccao = data;
            return Task.CompletedTask;
        }
    }

    private sealed class EmailFake : IEmailEmergenciaService
    {
        public StatusEnvioEmail Status { get; set; } = StatusEnvioEmail.Enviado;
        public string? LancarParaDestino { get; set; }
        public int Acionamentos { get; private set; }
        public string? UltimoDestino { get; private set; }
        public int Avisos { get; private set; }
        public int Retornos { get; private set; }

        private ResultadoEnvioEmail Resultado(string destino)
        {
            if (destino == LancarParaDestino)
                throw new InvalidOperationException("falha simulada");
            return Status switch
            {
                StatusEnvioEmail.Enviado => ResultadoEnvioEmail.Enviado(),
                StatusEnvioEmail.Desativado => ResultadoEnvioEmail.Desativado(),
                _ => ResultadoEnvioEmail.Falhou("falha simulada"),
            };
        }

        public Task<ResultadoEnvioEmail> EnviarAcionamentoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataUltimoCheckin,
            CancellationToken cancellationToken = default)
        {
            Acionamentos++;
            UltimoDestino = destino;
            return Task.FromResult(Resultado(destino));
        }

        public Task<ResultadoEnvioEmail> EnviarAvisoUsuarioAsync(
            string destino, string nomeUsuario,
            CancellationToken cancellationToken = default)
        {
            Avisos++;
            return Task.FromResult(Resultado(destino));
        }

        public Task<ResultadoEnvioEmail> EnviarRetornoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataRetorno,
            CancellationToken cancellationToken = default)
        {
            Retornos++;
            return Task.FromResult(Resultado(destino));
        }

        public Task<ResultadoEnvioEmail> EnviarTesteAsync(
            string destino,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Resultado(destino));
    }

    private sealed class WhatsAppFake : IWhatsAppEmergenciaService
    {
        public StatusEnvioWhatsApp Status { get; set; } = StatusEnvioWhatsApp.Enviado;
        public int Acionamentos { get; private set; }
        public int Avisos { get; private set; }
        public int Retornos { get; private set; }
        public string? UltimoDestino { get; private set; }

        private ResultadoEnvioWhatsApp Resultado() => Status switch
        {
            StatusEnvioWhatsApp.Enviado => ResultadoEnvioWhatsApp.Enviado("SM123"),
            StatusEnvioWhatsApp.Desativado => ResultadoEnvioWhatsApp.Desativado(),
            _ => ResultadoEnvioWhatsApp.Falhou("falha simulada"),
        };

        public Task<ResultadoEnvioWhatsApp> EnviarAcionamentoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataUltimoCheckin,
            CancellationToken cancellationToken = default)
        {
            Acionamentos++;
            UltimoDestino = destino;
            return Task.FromResult(Resultado());
        }

        public Task<ResultadoEnvioWhatsApp> EnviarAvisoUsuarioAsync(
            string destino, string nomeUsuario,
            CancellationToken cancellationToken = default)
        {
            Avisos++;
            return Task.FromResult(Resultado());
        }

        public Task<ResultadoEnvioWhatsApp> EnviarRetornoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataRetorno,
            CancellationToken cancellationToken = default)
        {
            Retornos++;
            return Task.FromResult(Resultado());
        }

        public Task<ResultadoEnvioWhatsApp> EnviarTesteAsync(
            string destino,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Resultado());
    }

    private sealed class SmsFake : ISmsEmergenciaService
    {
        public StatusEnvioSms Status { get; set; } = StatusEnvioSms.Enviado;
        public int Acionamentos { get; private set; }
        public int Retornos { get; private set; }
        public string? UltimoDestino { get; private set; }

        private ResultadoEnvioSms Resultado() => Status switch
        {
            StatusEnvioSms.Enviado => ResultadoEnvioSms.Enviado("SM456"),
            StatusEnvioSms.Desativado => ResultadoEnvioSms.Desativado(),
            _ => ResultadoEnvioSms.Falhou("falha simulada"),
        };

        public Task<ResultadoEnvioSms> EnviarAcionamentoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataUltimoCheckin,
            CancellationToken cancellationToken = default)
        {
            Acionamentos++;
            UltimoDestino = destino;
            return Task.FromResult(Resultado());
        }

        public Task<ResultadoEnvioSms> EnviarRetornoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataRetorno,
            CancellationToken cancellationToken = default)
        {
            Retornos++;
            return Task.FromResult(Resultado());
        }

        public Task<ResultadoEnvioSms> EnviarTesteAsync(
            string destino,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Resultado());
    }

    private sealed class LigacaoFake : ILigacaoEmergenciaService
    {
        public StatusLigacaoEmergencia Status { get; set; } =
            StatusLigacaoEmergencia.Atendida;
        public int Chamadas { get; private set; }

        public Task<ResultadoLigacaoEmergencia> LigarAcionamentoContatoAsync(
            string destino, string nomeUsuario, DateOnly dataUltimoCheckin,
            CancellationToken cancellationToken = default)
        {
            Chamadas++;
            var resultado = Status switch
            {
                StatusLigacaoEmergencia.Atendida =>
                    ResultadoLigacaoEmergencia.Atendida("CA123", 40),
                StatusLigacaoEmergencia.NaoAtendida =>
                    ResultadoLigacaoEmergencia.NaoAtendida("CA123", "caixa postal"),
                StatusLigacaoEmergencia.Desativado =>
                    ResultadoLigacaoEmergencia.Desativado(),
                _ => ResultadoLigacaoEmergencia.Falhou("falha simulada"),
            };
            return Task.FromResult(resultado);
        }

        public Task<ResultadoLigacaoEmergencia> LigarTesteAsync(
            string destino,
            CancellationToken cancellationToken = default) =>
            LigarAcionamentoContatoAsync(
                destino, string.Empty, default, cancellationToken);
    }

    private sealed class Cenario
    {
        public RepositorioFake Repo { get; } = new();
        public EmailFake Email { get; } = new();
        public WhatsAppFake WhatsApp { get; } = new();
        public SmsFake Sms { get; } = new();
        public LigacaoFake Ligacao { get; } = new();
        public RelogioFake Relogio { get; } = new() { Agora = Deteccao };

        public EpisodiosEmergenciaService Servico => new(
            Repo, Email, WhatsApp, Sms, Ligacao, Relogio,
            Mock.Of<ILogger<EpisodiosEmergenciaService>>());
    }

    private static CandidatoEpisodioEmergencia Candidato(
        Guid? usuarioId = null,
        string email = "maria@example.com",
        DateOnly? dataAtual = null,
        bool semCheckin = false,
        DateTimeOffset? criadoEm = null,
        DateTimeOffset? ultimoHeartbeat = null,
        string? estado = null,
        bool temCanalEntregue = false,
        string? canaisEntreguesCsv = null,
        int maiorTentativaAcionamento = 0,
        int maiorTentativaLigacao = 0,
        int maiorTentativaRetorno = 0,
        DateTimeOffset? ultimaTentativaAcionamento = null,
        DateTimeOffset? ultimaTentativaRetorno = null,
        string contatoEmail = "joao@example.com",
        string contatoWhatsapp = "11988888888") => new()
    {
        UsuarioId = usuarioId ?? Guid.NewGuid(),
        Nome = "Maria",
        Email = email,
        Whatsapp = "11999999999",
        ContatoEmergenciaNome = "João",
        ContatoEmergenciaEmail = contatoEmail,
        ContatoEmergenciaWhatsapp = contatoWhatsapp,
        DataUltimoCheckin = D,
        DataUltimoCheckinAtual = semCheckin ? null : dataAtual ?? D,
        CriadoEm = criadoEm ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        UltimoHeartbeatEm = ultimoHeartbeat,
        Estado = estado,
        TemCanalEntregue = temCanalEntregue,
        CanaisEntreguesCsv = canaisEntreguesCsv,
        MaiorTentativaAcionamento = maiorTentativaAcionamento,
        MaiorTentativaLigacao = maiorTentativaLigacao,
        MaiorTentativaRetorno = maiorTentativaRetorno,
        UltimaTentativaAcionamentoEm = ultimaTentativaAcionamento,
        UltimaTentativaRetornoEm = ultimaTentativaRetorno,
    };

    // ── Detecção e camadas 1–2 ───────────────────────────────────────────

    [Fact]
    public async Task Deteccao_ElegivelSemHeartbeat_AvisaUsuarioEAbreJanela()
    {
        var c = new Cenario();
        var candidato = Candidato();
        c.Repo.CandidatosDeteccao.Add(candidato);

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(1);
        c.WhatsApp.Avisos.Should().Be(1);
        c.Sms.Acionamentos.Should().Be(0);
        c.Ligacao.Chamadas.Should().Be(0);
        var estado = c.Repo.EstadosSalvos.Should().ContainSingle().Subject;
        estado.Estado.Should().Be(EstadosEpisodioEmergencia.AguardandoResposta);
        estado.Janela.Should().Be(Deteccao + TimeSpan.FromHours(6));
        c.Repo.Tentativas.Values.Should()
            .OnlyContain(t => t.Status == StatusTentativaEmergencia.Enviado);
        c.Repo.UltimaDeteccao.Should().Be(new DateOnly(2026, 12, 30));
    }

    [Fact]
    public async Task Deteccao_CheckinOntem_NaoAbreEpisodio()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(dataAtual: new DateOnly(2026, 12, 29)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().BeEmpty();
    }

    [Fact]
    public async Task Deteccao_NuncaFezCheckinContaNova_NaoAbreEpisodio()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(
            semCheckin: true, criadoEm: Deteccao.AddHours(-47)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().BeEmpty();
    }

    [Fact]
    public async Task Deteccao_NuncaFezCheckinConta48h_AvisaUsuario()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(
            semCheckin: true, criadoEm: Deteccao.AddHours(-49)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(1);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Estado.Should().Be(EstadosEpisodioEmergencia.AguardandoResposta);
    }

    [Fact]
    public async Task Deteccao_HeartbeatRecente_SuspendeSemAvisar()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(
            Candidato(ultimoHeartbeat: Deteccao.AddHours(-2)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(0);
        c.WhatsApp.Avisos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Estado.Should().Be(EstadosEpisodioEmergencia.HeartbeatAtivo);
    }

    [Fact]
    public async Task Deteccao_HeartbeatParouDeVir_AndaParaCamada2NoDiaSeguinte()
    {
        var c = new Cenario();
        // Ontem suspenso; hoje o último heartbeat já tem mais de 24h.
        c.Repo.CandidatosDeteccao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.HeartbeatAtivo,
            ultimoHeartbeat: Deteccao.AddHours(-30)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Avisos.Should().Be(1);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Estado.Should().Be(EstadosEpisodioEmergencia.AguardandoResposta);
    }

    [Fact]
    public async Task Deteccao_Repetida_NaoDuplicaAviso()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato());

        await c.Servico.ExecutarDeteccaoAsync();
        await c.Servico.ExecutarDeteccaoAsync();

        // A trava é a unicidade da tentativa: segunda rodada não reenvia.
        c.Email.Avisos.Should().Be(1);
        c.WhatsApp.Avisos.Should().Be(1);
    }

    [Fact]
    public async Task Deteccao_FalhaNumUsuario_NaoDerrubaOsOutros()
    {
        var c = new Cenario();
        var quebrado = Candidato(email: "quebrada@example.com");
        var saudavel = Candidato(email: "saudavel@example.com");
        c.Email.LancarParaDestino = quebrado.Email;
        c.Repo.CandidatosDeteccao.Add(quebrado);
        c.Repo.CandidatosDeteccao.Add(saudavel);

        await c.Servico.ExecutarDeteccaoAsync();

        // O segundo usuário foi avaliado e avisado mesmo com o primeiro
        // explodindo no canal de e-mail.
        c.Repo.EstadosSalvos.Should().Contain(
            e => e.UsuarioId == saudavel.UsuarioId
                 && e.Estado == EstadosEpisodioEmergencia.AguardandoResposta);
    }

    // ── Expiração da janela e acionamento ────────────────────────────────

    [Fact]
    public async Task JanelaExpirada_SemCheckin_AcionaTresCanaisSemLigar()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Email.Acionamentos.Should().Be(1);
        c.WhatsApp.Acionamentos.Should().Be(1);
        c.Sms.Acionamentos.Should().Be(1);
        c.Ligacao.Chamadas.Should().Be(0);
        var estado = c.Repo.EstadosSalvos.Should().ContainSingle().Subject;
        estado.Estado.Should().Be(EstadosEpisodioEmergencia.Disparado);
        estado.Proxima.Should().BeNull();
    }

    [Fact]
    public async Task JanelaExpirada_ComCheckinNaJanela_CancelaSemAcionar()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta,
            dataAtual: new DateOnly(2026, 12, 30)));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Email.Acionamentos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Estado.Should().Be(EstadosEpisodioEmergencia.Cancelado);
    }

    [Fact]
    public async Task JanelaExpirada_HeartbeatNaJanela_NaoCancela()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        // Heartbeat fresquinho, mas nenhum check-in: aciona mesmo assim.
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta,
            ultimoHeartbeat: Expiracao.AddMinutes(-5)));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Email.Acionamentos.Should().Be(1);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Estado.Should().Be(EstadosEpisodioEmergencia.Disparado);
    }

    [Fact]
    public async Task Acionamento_UmCanalFalha_NaoLiga()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Email.Status = StatusEnvioEmail.Falhou;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Ligacao.Chamadas.Should().Be(0);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Proxima.Should().BeNull();
    }

    [Fact]
    public async Task Acionamento_TresFalham_LigaEAgendaSegundaTentativa()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Email.Status = StatusEnvioEmail.Falhou;
        c.WhatsApp.Status = StatusEnvioWhatsApp.Falhou;
        c.Sms.Status = StatusEnvioSms.Falhou;
        c.Ligacao.Status = StatusLigacaoEmergencia.NaoAtendida;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Ligacao.Chamadas.Should().Be(1);
        var estado = c.Repo.EstadosSalvos.Should().ContainSingle().Subject;
        estado.Estado.Should().Be(EstadosEpisodioEmergencia.Disparado);
        estado.Proxima.Should().Be(Expiracao + TimeSpan.FromMinutes(30));
    }

    [Fact]
    public async Task Acionamento_TresFalhamLigacaoAtendida_NaoAgendaRetry()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Email.Status = StatusEnvioEmail.Falhou;
        c.WhatsApp.Status = StatusEnvioWhatsApp.Falhou;
        c.Sms.Status = StatusEnvioSms.Falhou;
        c.Ligacao.Status = StatusLigacaoEmergencia.Atendida;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Ligacao.Chamadas.Should().Be(1);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Proxima.Should().BeNull();
        c.Repo.Tentativas.Values.Should().Contain(
            t => t.Status == StatusTentativaEmergencia.Enviado
                 && t.ProvedorId == "CA123");
    }

    [Fact]
    public async Task RetryLigacao_SegundaTentativa_NaoAgendaTerceira()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao.AddMinutes(30);
        c.Ligacao.Status = StatusLigacaoEmergencia.NaoAtendida;
        c.Repo.RetriesLigacao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            maiorTentativaLigacao: 1));

        await c.Servico.ExecutarRetriesLigacaoAsync();

        c.Ligacao.Chamadas.Should().Be(1);
        // Tentativa registrada com o número 2 e sem novo agendamento.
        c.Repo.Tentativas.Keys.Should().Contain(
            k => k.Item4 == CanaisNotificacaoEmergencia.Ligacao && k.Item5 == 2);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Proxima.Should().BeNull();
    }

    [Fact]
    public async Task RetryLigacao_UsuarioVoltou_NaoLiga()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao.AddMinutes(30);
        c.Repo.RetriesLigacao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            dataAtual: new DateOnly(2026, 12, 31),
            maiorTentativaLigacao: 1));

        await c.Servico.ExecutarRetriesLigacaoAsync();

        c.Ligacao.Chamadas.Should().Be(0);
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Proxima.Should().BeNull();
    }

    [Fact]
    public async Task Acionamento_CanaisDesativados_RegistraDesativadoSemEnviar()
    {
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        c.Email.Status = StatusEnvioEmail.Desativado;
        c.WhatsApp.Status = StatusEnvioWhatsApp.Desativado;
        c.Sms.Status = StatusEnvioSms.Desativado;
        c.Ligacao.Status = StatusLigacaoEmergencia.Desativado;
        c.Repo.JanelasExpiradas.Add(Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta));

        await c.Servico.ExecutarExpiracoesAsync();

        c.Repo.Tentativas.Values.Should()
            .OnlyContain(t => t.Status == StatusTentativaEmergencia.Desativado);
        // Sem entrega, a 2ª tentativa de ligação fica agendada e a
        // repetição do dia seguinte continua possível (RF-704.2).
        c.Repo.EstadosSalvos.Should().ContainSingle()
            .Which.Proxima.Should().Be(Expiracao + TimeSpan.FromMinutes(30));
    }

    // ── Repetição (RF-704.2) ─────────────────────────────────────────────

    [Fact]
    public async Task Deteccao_DisparadoSemEntrega_RepeticaoNoDiaSeguinte()
    {
        var c = new Cenario();
        // Acionou ontem (rodada 1), nada entregou; hoje repete na rodada 2.
        c.Repo.CandidatosDeteccao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            maiorTentativaAcionamento: 1,
            maiorTentativaLigacao: 2,
            ultimaTentativaAcionamento: Deteccao.AddDays(-1)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Acionamentos.Should().Be(1);
        c.WhatsApp.Acionamentos.Should().Be(1);
        c.Sms.Acionamentos.Should().Be(1);
        c.Ligacao.Chamadas.Should().Be(0);
        c.Repo.Tentativas.Keys.Should().OnlyContain(k => k.Item5 == 2);
    }

    [Fact]
    public async Task Deteccao_DisparadoSemEntregaJaTentouHoje_NaoRepete()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            maiorTentativaAcionamento: 1,
            ultimaTentativaAcionamento: Deteccao.AddHours(-3)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Acionamentos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().BeEmpty();
    }

    [Fact]
    public async Task Deteccao_DisparadoComEntrega_NuncaRepete()
    {
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            temCanalEntregue: true,
            canaisEntreguesCsv: "email",
            maiorTentativaAcionamento: 1,
            ultimaTentativaAcionamento: Deteccao.AddDays(-1)));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.Acionamentos.Should().Be(0);
        c.Repo.EstadosSalvos.Should().BeEmpty();
    }

    // ── Aviso de retorno (RF-705) ────────────────────────────────────────

    [Fact]
    public async Task Retorno_SoCanaisQueFuncionaram_UmaVez()
    {
        var c = new Cenario();
        var candidato = Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            dataAtual: new DateOnly(2026, 12, 31),
            temCanalEntregue: true,
            canaisEntreguesCsv: "email,whatsapp");
        c.Repo.RetornoPendente = candidato;

        await c.Servico.ProcessarRetornoAsync(
            candidato.UsuarioId, new DateOnly(2026, 12, 31));
        await c.Servico.ProcessarRetornoAsync(
            candidato.UsuarioId, new DateOnly(2026, 12, 31));

        c.Email.Retornos.Should().Be(1);
        c.WhatsApp.Retornos.Should().Be(1);
        c.Sms.Retornos.Should().Be(0);
    }

    [Fact]
    public async Task Retorno_SemAcionamento_NaoEnvia()
    {
        var c = new Cenario();
        c.Repo.RetornoPendente = null;

        await c.Servico.ProcessarRetornoAsync(Guid.NewGuid(), new DateOnly(2026, 12, 31));

        c.Email.Retornos.Should().Be(0);
        c.WhatsApp.Retornos.Should().Be(0);
        c.Sms.Retornos.Should().Be(0);
    }

    [Fact]
    public async Task Retorno_FalhouHoje_NaoRepeteNoMesmoDia()
    {
        var c = new Cenario();
        var candidato = Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            dataAtual: new DateOnly(2026, 12, 30),
            temCanalEntregue: true,
            canaisEntreguesCsv: "email",
            maiorTentativaRetorno: 1,
            ultimaTentativaRetorno: Deteccao.AddHours(-2));
        c.Repo.RetornoPendente = candidato;

        await c.Servico.ProcessarRetornoAsync(
            candidato.UsuarioId, new DateOnly(2026, 12, 30));

        c.Email.Retornos.Should().Be(0);
    }

    // ── Recuperação e próximo evento ─────────────────────────────────────

    [Theory]
    // Última detecção anteontem, agora de manhã: perdida, roda já.
    [InlineData("2026-12-28", "2026-12-30T13:00:00Z", true)]
    // Última ontem, agora de manhã: espera as 20h50 de hoje.
    [InlineData("2026-12-29", "2026-12-30T13:00:00Z", false)]
    // Última ontem, agora 20h50 SP: devida.
    [InlineData("2026-12-29", "2026-12-30T23:50:00Z", true)]
    // Já rodou hoje: não repete.
    [InlineData("2026-12-30", "2026-12-30T23:55:00Z", false)]
    public void DeteccaoDevida_RecuperacaoAposQueda(
        string ultima, string agora, bool esperado)
    {
        var resultado = AgendamentoEmergencia.DeteccaoDevida(
            DateOnly.Parse(ultima),
            DateTimeOffset.Parse(agora));

        resultado.Should().Be(esperado);
    }

    [Fact]
    public async Task Ciclo_DeteccaoPerdida_RodaNaSubida()
    {
        var c = new Cenario();
        // API fora do ar ontem às 20h50; voltou hoje de manhã.
        c.Relogio.Agora = new DateTimeOffset(2026, 12, 31, 13, 0, 0, TimeSpan.Zero);
        c.Repo.UltimaDeteccao = new DateOnly(2026, 12, 29);
        c.Repo.CandidatosDeteccao.Add(Candidato());

        await c.Servico.ExecutarCicloAsync();

        c.Email.Avisos.Should().Be(1);
        c.Repo.UltimaDeteccao.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public async Task ProximoEvento_RespeitaPendenteETetoDeUmaHora()
    {
        var c = new Cenario();
        c.Relogio.Agora = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        // Sem pendente: teto de 1h vence a detecção das 20h50.
        var semPendente = await c.Servico.CalcularProximoEventoAsync();
        semPendente.Should().Be(c.Relogio.Agora + TimeSpan.FromHours(1));

        // Janela expirando em 20 min: acorda nela.
        c.Repo.ProximoPendente = c.Relogio.Agora + TimeSpan.FromMinutes(20);
        var comPendente = await c.Servico.CalcularProximoEventoAsync();
        comPendente.Should().Be(c.Relogio.Agora + TimeSpan.FromMinutes(20));
    }

    // ── Lacunas fechadas na revisão da 7.7 ─────────────────────────────

    [Fact]
    public async Task Deteccao_Camada2CanaisDesativados_AbreJanelaMesmoAssim()
    {
        // RF-702.2 + RF-708.2: sem credencial o aviso não sai, mas a
        // janela de 6h abre e o episódio anda — canal desativado não
        // trava a regra, e fica registrado como 'desativado'.
        var c = new Cenario();
        c.Email.Status = StatusEnvioEmail.Desativado;
        c.WhatsApp.Status = StatusEnvioWhatsApp.Desativado;
        c.Repo.CandidatosDeteccao.Add(Candidato());

        await c.Servico.ExecutarDeteccaoAsync();

        var estado = c.Repo.EstadosSalvos.Should().ContainSingle().Subject;
        estado.Estado.Should().Be(EstadosEpisodioEmergencia.AguardandoResposta);
        estado.Janela.Should().Be(Deteccao + TimeSpan.FromHours(6));
        c.Repo.Tentativas.Values.Should()
            .OnlyContain(t => t.Status == StatusTentativaEmergencia.Desativado);
    }

    [Fact]
    public async Task Acionamento_TentativaJaRegistrada_NaoReenviaCanal()
    {
        // RF-704.3: processo morto no meio deixou a tentativa de e-mail
        // registrada ('tentando'); ao voltar, esse canal não reenvia e
        // os demais completam o acionamento sem ligação.
        var c = new Cenario();
        c.Relogio.Agora = Expiracao;
        var candidato = Candidato(
            estado: EstadosEpisodioEmergencia.AguardandoResposta);
        c.Repo.Tentativas[(
            candidato.UsuarioId, D, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Email, 1)] =
            (StatusTentativaEmergencia.Tentando, null, null);
        c.Repo.JanelasExpiradas.Add(candidato);

        await c.Servico.ExecutarExpiracoesAsync();

        c.Email.Acionamentos.Should().Be(0);
        c.WhatsApp.Acionamentos.Should().Be(1);
        c.Sms.Acionamentos.Should().Be(1);
        c.Ligacao.Chamadas.Should().Be(0);
    }

    [Fact]
    public async Task Repeticao_ContatoAlteradoNoMeioDoEpisodio_UsaDadosNovos()
    {
        // RF-707.3: usuário trocou o contato depois do acionamento que
        // falhou em tudo; a repetição do dia seguinte vai para os dados
        // novos, não para os do episódio original.
        var c = new Cenario();
        c.Repo.CandidatosDeteccao.Add(Candidato(
            estado: EstadosEpisodioEmergencia.Disparado,
            maiorTentativaAcionamento: 1,
            maiorTentativaLigacao: 2,
            ultimaTentativaAcionamento: Deteccao.AddDays(-1),
            contatoEmail: "novo-contato@example.com",
            contatoWhatsapp: "11977777777"));

        await c.Servico.ExecutarDeteccaoAsync();

        c.Email.UltimoDestino.Should().Be("novo-contato@example.com");
        c.WhatsApp.UltimoDestino.Should().Be("11977777777");
        c.Sms.UltimoDestino.Should().Be("11977777777");
    }
}
