using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProvaVida.Mobile.Application.Lembretes;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Entities;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Tests.Lembretes;

/// <summary>
/// Testes das regras de lembretes locais (Fase 6, task 6.1): matriz de
/// datas/horas do cálculo puro e o recálculo completo com estado e agendador
/// falsos. Datas fixas e relógio injetado — nada depende do dia da execução.
/// Referência: segunda-feira 2026-12-07 é o dia D nos cenários abaixo.
/// </summary>
public class LembreteCheckinServiceTests
{
    private static readonly DateOnly Segunda = new(2026, 12, 7);
    private static readonly Guid UsuarioId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly Mock<ICheckinRepository> _checkinRepository = new();
    private readonly EstadoStoreFake _estadoStore = new();
    private readonly AgendadorFake _agendador = new();

    private LembreteCheckinService CriarServico(DateTime agoraLocal)
    {
        return new LembreteCheckinService(
            _checkinRepository.Object,
            _estadoStore,
            _agendador,
            new RelogioFake(agoraLocal),
            NullLogger<LembreteCheckinService>.Instance);
    }

    private static DateTime Em(DateOnly dia, int hora, int minuto = 0) =>
        dia.ToDateTime(new TimeOnly(hora, minuto));

    private static LembreteAgendado Diario(DateOnly dia) =>
        new(TipoLembrete.Diario, Em(dia, LembretesCheckinConstantes.HoraLembreteDiario));

    private static LembreteAgendado SegundoDia(DateOnly dia) =>
        new(TipoLembrete.SegundoDia, Em(dia, LembretesCheckinConstantes.HoraLembreteSegundoDia));

    // ── Cálculo puro ─────────────────────────────────────────────────────────

    [Fact]
    public void Calcular_CheckinHojeAntesDas20h_AgendaAmanha20hED2As21h()
    {
        var servico = CriarServico(Em(Segunda, 10));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(Segunda, 10));

        alarmes.Should().Equal(Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_CheckinHojeDepoisDas20h_NaoAgendaHoje()
    {
        var servico = CriarServico(Em(Segunda, 20, 30));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(Segunda, 20, 30));

        alarmes.Should().Equal(Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_D1AntesDas20h_AgendaHoje20hED2As21h()
    {
        var terca = Segunda.AddDays(1);
        var servico = CriarServico(Em(terca, 10));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(terca, 10));

        alarmes.Should().Equal(Diario(terca), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_D1DepoisDas20h_AgendaD2As20hE21h()
    {
        var terca = Segunda.AddDays(1);
        var servico = CriarServico(Em(terca, 20, 5));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(terca, 20, 5));

        alarmes.Should().Equal(
            Diario(Segunda.AddDays(2)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_D2AntesDas20h_AgendaHoje20hE21h()
    {
        var quarta = Segunda.AddDays(2);
        var servico = CriarServico(Em(quarta, 9));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(quarta, 9));

        alarmes.Should().Equal(Diario(quarta), SegundoDia(quarta));
    }

    [Fact]
    public void Calcular_D2Entre20hE21h_SoLembreteDoSegundoDia()
    {
        var quarta = Segunda.AddDays(2);
        var servico = CriarServico(Em(quarta, 20, 30));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(quarta, 20, 30));

        alarmes.Should().Equal(SegundoDia(quarta));
    }

    [Fact]
    public void Calcular_D2DepoisDas21h_Silencio()
    {
        var quarta = Segunda.AddDays(2);
        var servico = CriarServico(Em(quarta, 21, 1));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(quarta, 21, 1));

        alarmes.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_DepoisDoD2_SilencioAteProximoCheckin()
    {
        var quinta = Segunda.AddDays(3);
        var servico = CriarServico(Em(quinta, 10));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(quinta, 10));

        alarmes.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_NuncaFezCheckin_DEhPrimeiroLogin()
    {
        // Primeiro login na segunda; na terça de manhã, lembrete hoje 20h e
        // segundo dia na quarta 21h (requirements, Definições).
        var terca = Segunda.AddDays(1);
        var servico = CriarServico(Em(terca, 10));

        var alarmes = servico.CalcularProximosAlarmes(null, Segunda, Em(terca, 10));

        alarmes.Should().Equal(Diario(terca), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_SemCheckinNemPrimeiroLogin_DEhHoje()
    {
        var servico = CriarServico(Em(Segunda, 10));

        var alarmes = servico.CalcularProximosAlarmes(null, null, Em(Segunda, 10));

        alarmes.Should().Equal(Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public void Calcular_ExatamenteAs20h_ConsideraHorarioPassado()
    {
        var terca = Segunda.AddDays(1);
        var servico = CriarServico(Em(terca, 20));

        var alarmes = servico.CalcularProximosAlarmes(Segunda, null, Em(terca, 20));

        alarmes.Should().Equal(
            Diario(Segunda.AddDays(2)), SegundoDia(Segunda.AddDays(2)));
    }

    // ── Recálculo completo ───────────────────────────────────────────────────

    [Fact]
    public async Task Recalcular_PrimeiroLoginSemCheckin_GravaEstadoEAgenda()
    {
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(Array.Empty<Checkin>()));
        var servico = CriarServico(Em(Segunda, 10));

        await servico.RecalcularAsync(UsuarioId);

        _estadoStore.Estado.UsuarioId.Should().Be(UsuarioId);
        _estadoStore.Estado.PrimeiroLogin.Should().Be(Segunda);
        _estadoStore.Estado.UltimoCheckin.Should().BeNull();
        _agendador.UltimaLista.Should().Equal(
            Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public async Task Recalcular_ComCheckinHoje_UsaUltimoCheckinDoBanco()
    {
        var checkins = new[]
        {
            new Checkin { Id = Guid.NewGuid(), UsuarioId = UsuarioId, Data = Segunda.AddDays(-3) },
            new Checkin { Id = Guid.NewGuid(), UsuarioId = UsuarioId, Data = Segunda }
        };
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(checkins));
        var servico = CriarServico(Em(Segunda, 19));

        await servico.RecalcularAsync(UsuarioId);

        _estadoStore.Estado.UltimoCheckin.Should().Be(Segunda);
        _agendador.UltimaLista.Should().Equal(
            Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public async Task Recalcular_DuasVezesMesmoEstado_Idempotente()
    {
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(Array.Empty<Checkin>()));
        var servico = CriarServico(Em(Segunda, 10));

        await servico.RecalcularAsync(UsuarioId);
        var primeira = _agendador.UltimaLista;
        await servico.RecalcularAsync(UsuarioId);

        _agendador.Chamadas.Should().Be(2);
        _agendador.UltimaLista.Should().Equal(primeira);
        _estadoStore.Estado.PrimeiroLogin.Should().Be(Segunda);
    }

    [Fact]
    public async Task Recalcular_TrocaDeUsuario_DescartaEstadoAnterior()
    {
        _estadoStore.Estado = new EstadoLembretes
        {
            UsuarioId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            UltimoCheckin = Segunda.AddDays(-10),
            PrimeiroLogin = Segunda.AddDays(-30),
            PermissaoAvisada = true
        };
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(Array.Empty<Checkin>()));
        var servico = CriarServico(Em(Segunda, 10));

        await servico.RecalcularAsync(UsuarioId);

        _estadoStore.Estado.UsuarioId.Should().Be(UsuarioId);
        _estadoStore.Estado.PrimeiroLogin.Should().Be(Segunda);
        _estadoStore.Estado.UltimoCheckin.Should().BeNull();
        _estadoStore.Estado.PermissaoAvisada.Should().BeFalse();
    }

    [Fact]
    public async Task Recalcular_DepoisDoD2_AgendaListaVazia()
    {
        var checkins = new[]
        {
            new Checkin { Id = Guid.NewGuid(), UsuarioId = UsuarioId, Data = Segunda }
        };
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(checkins));
        var servico = CriarServico(Em(Segunda.AddDays(4), 10));

        await servico.RecalcularAsync(UsuarioId);

        _agendador.UltimaLista.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancelar_ComApagarEstado_CancelaELimpa()
    {
        _estadoStore.Estado = new EstadoLembretes { UsuarioId = UsuarioId };
        var servico = CriarServico(Em(Segunda, 10));

        await servico.CancelarAsync(apagarEstado: true);

        _agendador.Cancelamentos.Should().Be(1);
        _estadoStore.Estado.UsuarioId.Should().BeNull();
    }

    [Fact]
    public async Task Cancelar_SemApagarEstado_MantemEstado()
    {
        _estadoStore.Estado = new EstadoLembretes { UsuarioId = UsuarioId };
        var servico = CriarServico(Em(Segunda, 10));

        await servico.CancelarAsync(apagarEstado: false);

        _agendador.Cancelamentos.Should().Be(1);
        _estadoStore.Estado.UsuarioId.Should().Be(UsuarioId);
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    // ── DeveExibir (disparo do alarme, task 6.2) ─────────────────────────

    [Fact]
    public void DeveExibir_DiarioNoDiaD_NaoExibe()
    {
        CalculadoraLembretesCheckin.DeveExibir(TipoLembrete.Diario, Segunda, null, Segunda)
            .Should().BeFalse();
    }

    [Fact]
    public void DeveExibir_DiarioEmD1ED2_Exibe()
    {
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.Diario, Segunda, null, Segunda.AddDays(1))
            .Should().BeTrue();
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.Diario, Segunda, null, Segunda.AddDays(2))
            .Should().BeTrue();
    }

    [Fact]
    public void DeveExibir_DiarioDepoisDoD2_NaoExibe()
    {
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.Diario, Segunda, null, Segunda.AddDays(3))
            .Should().BeFalse();
    }

    [Fact]
    public void DeveExibir_SegundoDiaAntesDoD2_NaoExibe()
    {
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.SegundoDia, Segunda, null, Segunda.AddDays(1))
            .Should().BeFalse();
    }

    [Fact]
    public void DeveExibir_SegundoDiaEmD2_Exibe()
    {
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.SegundoDia, Segunda, null, Segunda.AddDays(2))
            .Should().BeTrue();
    }

    [Fact]
    public void DeveExibir_CheckinEmD1_MoveD_SegundoDiaNaoExibeEmD2Original()
    {
        // Check-in na terça move D: quarta é só D+1 do novo ciclo.
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.SegundoDia, Segunda.AddDays(1), null, Segunda.AddDays(2))
            .Should().BeFalse();
    }

    [Fact]
    public void DeveExibir_NuncaFezCheckin_DEhPrimeiroLogin()
    {
        CalculadoraLembretesCheckin.DeveExibir(TipoLembrete.Diario, null, Segunda, Segunda)
            .Should().BeFalse();
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.SegundoDia, null, Segunda, Segunda.AddDays(2))
            .Should().BeTrue();
    }

    // ── Lacunas fechadas na revisão de cobertura (task 6.4) ─────────────────

    [Fact]
    public void Constantes_TextosEHorariosSaoOsAprovados()
    {
        // RF-602.1 / RF-603.1: horários e textos aprovados por Carlos em
        // 2026-12-30, literais — mudar aqui exige nova aprovação dele.
        LembretesCheckinConstantes.HoraLembreteDiario.Should().Be(20);
        LembretesCheckinConstantes.HoraLembreteSegundoDia.Should().Be(21);
        LembretesCheckinConstantes.Titulo.Should().Be("ProvaVida");
        LembretesCheckinConstantes.TextoLembreteDiario.Should().Be(
            "Você ainda não fez seu check-in de hoje. Toque para confirmar que está tudo bem.");
        LembretesCheckinConstantes.TextoLembreteSegundoDia.Should().Be(
            "Faz 2 dias sem check-in. Faça o seu agora; se não fizer até amanhã, " +
            "seu contato de emergência será avisado.");
    }

    [Fact]
    public void Calcular_ExatamenteAs21hDoD2_Silencio()
    {
        var alarmes = CalculadoraLembretesCheckin.CalcularProximosAlarmes(
            ultimoCheckin: Segunda,
            primeiroLogin: null,
            agoraLocal: Em(Segunda.AddDays(2), 21));

        alarmes.Should().BeEmpty();
    }

    [Fact]
    public void DeveExibir_SegundoDiaAtrasadoDepoisDoD2_Exibe()
    {
        // Alarme inexato pode disparar depois da meia-noite do D+2; o aviso
        // do contato de emergência ainda deve aparecer (leitura da task 6.2).
        CalculadoraLembretesCheckin.DeveExibir(
                TipoLembrete.SegundoDia, Segunda, null, Segunda.AddDays(3))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Recalcular_RelogioAvancou_RecalculaParaAs20hLocais()
    {
        // RF-607.3: relógio/fuso mudou; o próximo recálculo corrige os
        // horários para 20h/21h locais do novo "agora".
        var checkins = new[]
        {
            new Checkin { Id = Guid.NewGuid(), UsuarioId = UsuarioId, Data = Segunda }
        };
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(checkins));

        await CriarServico(Em(Segunda, 10)).RecalcularAsync(UsuarioId);
        _agendador.UltimaLista.Should().Equal(
            Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));

        // Relógio adiantado para a manhã do dia seguinte, sem check-in novo.
        await CriarServico(Em(Segunda.AddDays(1), 9)).RecalcularAsync(UsuarioId);
        _agendador.UltimaLista.Should().Equal(
            Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public async Task Recalcular_LeituraDeCheckinsFalha_MantemUltimoCheckinDoEstado()
    {
        _estadoStore.Estado = new EstadoLembretes
        {
            UsuarioId = UsuarioId,
            UltimoCheckin = Segunda,
            PrimeiroLogin = Segunda.AddDays(-30)
        };
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Fail("banco indisponível"));
        var servico = CriarServico(Em(Segunda.AddDays(1), 10));

        await servico.RecalcularAsync(UsuarioId);

        _estadoStore.Estado.UltimoCheckin.Should().Be(Segunda);
        _agendador.UltimaLista.Should().Equal(
            Diario(Segunda.AddDays(1)), SegundoDia(Segunda.AddDays(2)));
    }

    [Fact]
    public async Task Recalcular_AgendadorLanca_NaoPropagaExcecao()
    {
        // Best-effort (design, "Pontos de chamada"): falha de lembrete nunca
        // bloqueia login, check-in ou abertura do app.
        _checkinRepository
            .Setup(r => r.GetByUsuarioIdAsync(UsuarioId))
            .ReturnsAsync(Result<IEnumerable<Checkin>>.Ok(Array.Empty<Checkin>()));
        var agendador = new Mock<IAgendadorLembretes>();
        agendador
            .Setup(a => a.AgendarAsync(It.IsAny<IReadOnlyList<LembreteAgendado>>()))
            .ThrowsAsync(new InvalidOperationException("AlarmManager indisponível"));
        var servico = new LembreteCheckinService(
            _checkinRepository.Object,
            _estadoStore,
            agendador.Object,
            new RelogioFake(Em(Segunda, 10)),
            NullLogger<LembreteCheckinService>.Instance);

        var acao = () => servico.RecalcularAsync(UsuarioId);

        await acao.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Cancelar_AgendadorLanca_NaoPropagaExcecao()
    {
        var agendador = new Mock<IAgendadorLembretes>();
        agendador
            .Setup(a => a.CancelarTodosAsync())
            .ThrowsAsync(new InvalidOperationException("AlarmManager indisponível"));
        var servico = new LembreteCheckinService(
            _checkinRepository.Object,
            _estadoStore,
            agendador.Object,
            new RelogioFake(Em(Segunda, 10)),
            NullLogger<LembreteCheckinService>.Instance);

        var acao = () => servico.CancelarAsync(apagarEstado: true);

        await acao.Should().NotThrowAsync();
    }

    private sealed class RelogioFake : TimeProvider
    {
        private readonly DateTimeOffset _agoraUtc;

        public RelogioFake(DateTime agoraLocal)
        {
            _agoraUtc = new DateTimeOffset(agoraLocal, TimeSpan.Zero);
        }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _agoraUtc;
    }

    private sealed class EstadoStoreFake : IEstadoLembretesStore
    {
        public EstadoLembretes Estado { get; set; } = new();

        public EstadoLembretes Ler() => Estado;

        public void Salvar(EstadoLembretes estado) => Estado = estado;

        public void Limpar() => Estado = new EstadoLembretes();
    }

    private sealed class AgendadorFake : IAgendadorLembretes
    {
        public IReadOnlyList<LembreteAgendado> UltimaLista { get; private set; } =
            Array.Empty<LembreteAgendado>();

        public int Chamadas { get; private set; }

        public int Cancelamentos { get; private set; }

        public Task AgendarAsync(IReadOnlyList<LembreteAgendado> lembretes)
        {
            Chamadas++;
            UltimaLista = lembretes;
            return Task.CompletedTask;
        }

        public Task CancelarTodosAsync()
        {
            Cancelamentos++;
            UltimaLista = Array.Empty<LembreteAgendado>();
            return Task.CompletedTask;
        }
    }
}
