using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 7.4 (canal de ligação de voz da Fase 7) com transporte
/// fake: nenhuma ligação real é feita nem crédito gasto (RF-708.4).
/// </summary>
public class LigacaoEmergenciaServiceTests
{
    private static readonly LigacaoEmergenciaOptions Options = new(
        "AC00000000000000000000000000000000",
        "auth-token-de-teste",
        "+5511999990000",
        IntervaloConsultaSegundos: 0);

    /// <summary>
    /// Transporte fake: registra a discagem e devolve os estados
    /// programados em sequência (o último se repete).
    /// </summary>
    private sealed class TransporteFake : ITransporteLigacao
    {
        private readonly Queue<EstadoLigacaoProvedor> _estados = new();

        public int Discagens { get; private set; }
        public int Consultas { get; private set; }
        public string? DestinoE164 { get; private set; }
        public string? Twiml { get; private set; }
        public string ProvedorId { get; init; } = "CA00000000000000000000000000000001";
        public Exception? ErroAoDiscar { get; init; }
        public Exception? ErroAoConsultar { get; init; }
        public bool EsperarCancelamento { get; init; }

        public TransporteFake ComEstados(params EstadoLigacaoProvedor[] estados)
        {
            foreach (var estado in estados)
                _estados.Enqueue(estado);
            return this;
        }

        public async Task<string> IniciarLigacaoAsync(
            string destinoE164,
            string twiml,
            CancellationToken cancellationToken)
        {
            Discagens++;
            DestinoE164 = destinoE164;
            Twiml = twiml;

            if (EsperarCancelamento)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            if (ErroAoDiscar is not null)
                throw ErroAoDiscar;

            return ProvedorId;
        }

        public Task<EstadoLigacaoProvedor> ConsultarEstadoAsync(
            string provedorId,
            CancellationToken cancellationToken)
        {
            Consultas++;

            if (ErroAoConsultar is not null)
                throw ErroAoConsultar;

            var estado = _estados.Count > 1
                ? _estados.Dequeue()
                : _estados.Peek();
            return Task.FromResult(estado);
        }
    }

    private static TwilioLigacaoEmergenciaService CriarServico(
        TransporteFake transporte, LigacaoEmergenciaOptions? options = null) =>
        new(options ?? Options, transporte,
            Mock.Of<ILogger<TwilioLigacaoEmergenciaService>>());

    private static EstadoLigacaoProvedor Estado(
        string status, string? atendidoPor = null, int? duracao = null) =>
        new(status, atendidoPor, duracao);

    // ── Atendida / não atendida ────────────────────────────────────────────

    [Fact]
    public async Task Ligacao_Atendida_DeveEsperarDesfechoEDevolverAtendida()
    {
        var transporte = new TransporteFake().ComEstados(
            Estado("ringing"),
            Estado("in-progress"),
            Estado("completed", "human", 42));
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "(11) 98765-4321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Atendida);
        resultado.ProvedorId.Should().Be(transporte.ProvedorId);
        resultado.DuracaoSegundos.Should().Be(42);
        resultado.Erro.Should().BeNull();
        transporte.Discagens.Should().Be(1);
        transporte.Consultas.Should().Be(3);
        transporte.DestinoE164.Should().Be("+5511987654321");
        transporte.Twiml.Should().Be(
            TemplatesLigacaoEmergencia.TwimlAcionamentoContato("Maria"));
    }

    [Fact]
    public async Task Ligacao_CaixaPostal_DeveDevolverNaoAtendida()
    {
        var transporte = new TransporteFake().ComEstados(
            Estado("completed", "machine_end_beep", 55));
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.NaoAtendida);
        resultado.ProvedorId.Should().Be(transporte.ProvedorId);
        resultado.Erro.Should().Contain("caixa postal");
    }

    [Theory]
    [InlineData("no-answer")]
    [InlineData("busy")]
    [InlineData("canceled")]
    public async Task Ligacao_SemAtender_DeveDevolverNaoAtendida(string status)
    {
        var transporte = new TransporteFake().ComEstados(Estado(status));
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.NaoAtendida);
        resultado.Erro.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Ligacao_FailedNoProvedor_DeveDevolverFalhou()
    {
        var transporte = new TransporteFake().ComEstados(Estado("failed"));
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Falhou);
    }

    // ── Texto aprovado e TwiML ─────────────────────────────────────────────

    [Fact]
    public void Template_DeveSerOTextoDeVozAprovadoLiteral()
    {
        TemplatesLigacaoEmergencia.TextoAcionamentoContato("Maria").Should().Be(
            "Aqui é o ProvaVida, aplicativo de prova de vida. Maria não faz " +
            "check-in há mais de 48 horas e você é o contato de emergência " +
            "dele(a). Por favor, tente falar com Maria ou verificar se " +
            "está tudo bem.");
    }

    [Fact]
    public void Twiml_DeveLerDuasVezesEmPtBrEEscaparNome()
    {
        var twiml = TemplatesLigacaoEmergencia.TwimlAcionamentoContato(
            "Maria & <João>");

        twiml.Should().Contain("language=\"pt-BR\"");
        twiml.Should().Contain("loop=\"2\"");
        twiml.Should().Contain("Maria &amp; &lt;João&gt;");
        twiml.Should().NotContain("<João>");
        twiml.Should().NotContain("Gather");
    }

    // ── Falha do provedor / destino / timeout / cancelamento ───────────────

    [Fact]
    public async Task Ligacao_ComFalhaAoDiscar_DeveDevolverFalhouSemLancar()
    {
        var transporte = new TransporteFake
        {
            ErroAoDiscar = new InvalidOperationException(
                "Twilio recusou a ligação (HTTP 400): código 21211: número inválido")
        };
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Falhou);
        resultado.ProvedorId.Should().BeNull();
        resultado.Erro.Should().Contain("21211");
        resultado.Erro.Should().NotContain(Options.AuthToken);
    }

    [Fact]
    public async Task Ligacao_ComFalhaAoConsultar_DeveDevolverFalhouSemLancar()
    {
        var transporte = new TransporteFake
        {
            ErroAoConsultar = new HttpRequestException("rede caiu")
        }.ComEstados(Estado("ringing"));
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Falhou);
        resultado.Erro.Should().Contain("rede caiu");
    }

    [Fact]
    public async Task Ligacao_ComDestinoInvalido_DeveFalharSemTocarRede()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "123", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Falhou);
        transporte.Discagens.Should().Be(0);
    }

    [Fact]
    public async Task Ligacao_SemDesfecho_DeveEstourarTimeoutEDevolverFalhou()
    {
        var transporte = new TransporteFake().ComEstados(Estado("ringing"));
        var servico = CriarServico(
            transporte, Options with { TimeoutSegundos = 1 });

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Falhou);
        resultado.Erro.Should().Contain("Timeout");
    }

    [Fact]
    public async Task Ligacao_CanceladaPeloChamador_DevePropagarCancelamento()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var acao = () => servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29), cts.Token);

        await acao.Should().ThrowAsync<OperationCanceledException>();
    }

    // ── Canal desativado ───────────────────────────────────────────────────

    [Fact]
    public async Task Desativado_DeveDevolverDesativadoSemLigar()
    {
        var servico = new LigacaoEmergenciaDesativadoService(
            Mock.Of<ILogger<LigacaoEmergenciaDesativadoService>>());

        var resultado = await servico.LigarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusLigacaoEmergencia.Desativado);
    }

    // ── Configuração TWILIO_* ──────────────────────────────────────────────

    private static Dictionary<string, string?> VariaveisCompletas() => new()
    {
        ["TWILIO_ACCOUNT_SID"] = "AC00000000000000000000000000000000",
        ["TWILIO_AUTH_TOKEN"] = "auth-token",
        ["TWILIO_VOICE_FROM"] = "(11) 99999-0000"
    };

    [Fact]
    public void Options_ComTodasVariaveis_DeveMontarConfiguracao()
    {
        var variaveis = VariaveisCompletas();

        var options = LigacaoEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+5511999990000");
        options.TimeoutSegundos.Should().Be(180);
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemVariaveis_DeveDevolverNullListandoNomes()
    {
        var options = LigacaoEmergenciaOptions.TryCreate(
            _ => null, out var faltantes);

        options.Should().BeNull();
        faltantes.Should().BeEquivalentTo(
            LigacaoEmergenciaOptions.VariaveisObrigatorias);
    }

    [Fact]
    public void Options_NomesAntigosERemetenteInternacional_DeveMontar()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["Twilio__AccountSid"] = "AC00000000000000000000000000000000",
            ["Twilio__AuthToken"] = "auth-token",
            ["Twilio__FromVoice"] = "+14155238886"
        };

        var options = LigacaoEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+14155238886");
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemRemetente_DeveDevolverNull()
    {
        var variaveis = VariaveisCompletas();
        variaveis.Remove("TWILIO_VOICE_FROM");

        var options = LigacaoEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle("TWILIO_VOICE_FROM");
    }

    [Fact]
    public void Options_ComRemetenteInvalido_DeveDevolverNull()
    {
        var variaveis = VariaveisCompletas();
        variaveis["TWILIO_VOICE_FROM"] = "123";

        var options = LigacaoEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle(
            f => f.StartsWith("TWILIO_VOICE_FROM"));
    }

    // ── Máscara de destino para log ────────────────────────────────────────

    [Theory]
    [InlineData("+5511987654321", "+55 (11) *****-4321")]
    [InlineData("11987654321", "+55 (11) *****-4321")]
    [InlineData("123", "***")]
    public void MascararDestino_DeveEsconderMeioDoNumero(
        string destino, string esperado)
    {
        TwilioLigacaoEmergenciaService.MascararDestino(destino)
            .Should().Be(esperado);
    }
}
