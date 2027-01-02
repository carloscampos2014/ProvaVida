using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 7.3 (canal de SMS da Fase 7) com transporte fake:
/// nenhuma mensagem real é enviada nem crédito gasto (RF-708.4).
/// </summary>
public class SmsEmergenciaServiceTests
{
    private static readonly SmsEmergenciaOptions Options = new(
        "AC00000000000000000000000000000000",
        "auth-token-de-teste",
        "+5511999990000");

    /// <summary>Transporte fake que registra a chamada e devolve o programado.</summary>
    private sealed class TransporteFake : ITransporteSms
    {
        public int Chamadas { get; private set; }
        public string? DestinoE164 { get; private set; }
        public string? Texto { get; private set; }
        public string ProvedorId { get; init; } = "SM00000000000000000000000000000001";
        public Exception? ErroProgramado { get; init; }
        public bool EsperarCancelamento { get; init; }

        public async Task<string> EnviarTextoAsync(
            string destinoE164,
            string texto,
            CancellationToken cancellationToken)
        {
            Chamadas++;
            DestinoE164 = destinoE164;
            Texto = texto;

            if (EsperarCancelamento)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            if (ErroProgramado is not null)
                throw ErroProgramado;

            return ProvedorId;
        }
    }

    private static TwilioSmsEmergenciaService CriarServico(
        TransporteFake transporte, SmsEmergenciaOptions? options = null) =>
        new(options ?? Options, transporte,
            Mock.Of<ILogger<TwilioSmsEmergenciaService>>());

    // ── Sucesso ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Acionamento_ComTransporteOk_DeveEnviarTextoAprovado()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "(11) 98765-4321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioSms.Enviado);
        resultado.ProvedorId.Should().Be(transporte.ProvedorId);
        resultado.Erro.Should().BeNull();
        transporte.Chamadas.Should().Be(1);
        transporte.DestinoE164.Should().Be("+5511987654321");
        transporte.Texto.Should().Be(
            TemplatesSmsEmergencia.TextoAcionamentoContato("Maria"));
    }

    [Fact]
    public async Task Retorno_ComTransporteOk_DeveEnviarTextoAprovado()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarRetornoContatoAsync(
            "+55 11 98765-4321", "Maria", new DateOnly(2026, 12, 31));

        resultado.Status.Should().Be(StatusEnvioSms.Enviado);
        transporte.DestinoE164.Should().Be("+5511987654321");
        transporte.Texto.Should().Be(
            TemplatesSmsEmergencia.TextoRetornoContato(
                "Maria", new DateOnly(2026, 12, 31)));
    }

    [Fact]
    public void Templates_DevemSerOsTextosAprovadosLiterais()
    {
        TemplatesSmsEmergencia.TextoAcionamentoContato("Maria").Should().Be(
            "ProvaVida: Maria não faz check-in há mais de 48 horas e não respondeu " +
            "aos lembretes do aplicativo. Você é o contato de emergência dele(a). " +
            "Por favor, tente falar com Maria ou verificar se está tudo bem.");
        TemplatesSmsEmergencia.TextoRetornoContato(
                "Maria", new DateOnly(2026, 12, 31))
            .Should().Be(
                "ProvaVida: Maria voltou a fazer check-in hoje (31/12/2026). " +
                "Obrigado por estar por perto.");
    }

    [Fact]
    public void Templates_DevemDeclararSegmentosUcs2()
    {
        // Acentos forçam UCS-2: 70 caracteres no 1º segmento, 67 nos demais.
        // Acionamento ~200 caracteres = 3 segmentos; retorno ~90 = 2.
        var acionamento = TemplatesSmsEmergencia.TextoAcionamentoContato("Maria");
        var retorno = TemplatesSmsEmergencia.TextoRetornoContato(
            "Maria", new DateOnly(2026, 12, 31));

        acionamento.Length.Should().BeGreaterThan(134).And.BeLessThanOrEqualTo(204);
        retorno.Length.Should().BeGreaterThan(70).And.BeLessThanOrEqualTo(134);
    }

    // ── Falha do provedor / destino / timeout ──────────────────────────────

    [Fact]
    public async Task Acionamento_ComFalhaDoProvedor_DeveDevolverFalhouSemLancar()
    {
        var transporte = new TransporteFake
        {
            ErroProgramado = new InvalidOperationException(
                "Twilio recusou o envio (HTTP 400): código 21211: número inválido")
        };
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioSms.Falhou);
        resultado.ProvedorId.Should().BeNull();
        resultado.Erro.Should().Contain("21211");
        resultado.Erro.Should().NotContain(Options.AuthToken);
    }

    [Fact]
    public async Task Acionamento_ComDestinoInvalido_DeveFalharSemTocarRede()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "123", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioSms.Falhou);
        transporte.Chamadas.Should().Be(0);
    }

    [Fact]
    public async Task Envio_QueEstouraTimeout_DeveDevolverFalhou()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte, Options with { TimeoutSegundos = 1 });

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioSms.Falhou);
        resultado.Erro.Should().Contain("Timeout");
    }

    [Fact]
    public async Task Envio_CanceladoPeloChamador_DevePropagarCancelamento()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var acao = () => servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29), cts.Token);

        await acao.Should().ThrowAsync<OperationCanceledException>();
    }

    // ── Canal desativado ───────────────────────────────────────────────────

    [Fact]
    public async Task Desativado_DeveDevolverDesativadoNosDoisEnvios()
    {
        var servico = new SmsEmergenciaDesativadoService(
            Mock.Of<ILogger<SmsEmergenciaDesativadoService>>());

        var acionamento = await servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));
        var retorno = await servico.EnviarRetornoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 31));

        acionamento.Status.Should().Be(StatusEnvioSms.Desativado);
        retorno.Status.Should().Be(StatusEnvioSms.Desativado);
    }

    // ── Configuração TWILIO_* ──────────────────────────────────────────────

    private static Dictionary<string, string?> VariaveisCompletas() => new()
    {
        ["TWILIO_ACCOUNT_SID"] = "AC00000000000000000000000000000000",
        ["TWILIO_AUTH_TOKEN"] = "auth-token",
        ["TWILIO_SMS_FROM"] = "(11) 99999-0000"
    };

    [Fact]
    public void Options_ComTodasVariaveis_DeveMontarConfiguracao()
    {
        var variaveis = VariaveisCompletas();

        var options = SmsEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+5511999990000");
        options.TimeoutSegundos.Should().Be(30);
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemVariaveis_DeveDevolverNullListandoNomes()
    {
        var options = SmsEmergenciaOptions.TryCreate(_ => null, out var faltantes);

        options.Should().BeNull();
        faltantes.Should().BeEquivalentTo(
            SmsEmergenciaOptions.VariaveisObrigatorias);
    }

    [Fact]
    public void Options_NomesAntigosERemetenteInternacional_DeveMontar()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["Twilio__AccountSid"] = "AC00000000000000000000000000000000",
            ["Twilio__AuthToken"] = "auth-token",
            ["Twilio__FromSms"] = "+14155238886"
        };

        var options = SmsEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+14155238886");
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemRemetente_DeveDevolverNull()
    {
        var variaveis = VariaveisCompletas();
        variaveis.Remove("TWILIO_SMS_FROM");

        var options = SmsEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle("TWILIO_SMS_FROM");
    }

    [Fact]
    public void Options_ComRemetenteInvalido_DeveDevolverNull()
    {
        var variaveis = VariaveisCompletas();
        variaveis["TWILIO_SMS_FROM"] = "123";

        var options = SmsEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle(
            f => f.StartsWith("TWILIO_SMS_FROM"));
    }

    // ── Máscara de destino para log ────────────────────────────────────────

    [Theory]
    [InlineData("+5511987654321", "+55 (11) *****-4321")]
    [InlineData("11987654321", "+55 (11) *****-4321")]
    [InlineData("123", "***")]
    public void MascararDestino_DeveEsconderMeioDoNumero(
        string destino, string esperado)
    {
        TwilioSmsEmergenciaService.MascararDestino(destino)
            .Should().Be(esperado);
    }
}
