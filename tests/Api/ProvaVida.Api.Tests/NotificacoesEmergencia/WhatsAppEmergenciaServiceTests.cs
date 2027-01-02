using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 7.2 (canal de WhatsApp da Fase 7) com transporte fake:
/// nenhuma mensagem real é enviada nem crédito gasto (RF-708.4).
/// </summary>
public class WhatsAppEmergenciaServiceTests
{
    private static readonly WhatsAppEmergenciaOptions Options = new(
        "AC00000000000000000000000000000000",
        "auth-token-de-teste",
        "+5511999990000",
        "HXtemplate-contato",
        "HXtemplate-aviso-usuario",
        "HXtemplate-retorno");

    /// <summary>Transporte fake que registra a chamada e devolve o programado.</summary>
    private sealed class TransporteFake : ITransporteWhatsApp
    {
        public int Chamadas { get; private set; }
        public string? DestinoE164 { get; private set; }
        public string? TemplateId { get; private set; }
        public string? Texto { get; private set; }
        public IReadOnlyList<string>? Variaveis { get; private set; }
        public string ProvedorId { get; init; } = "SM00000000000000000000000000000001";
        public Exception? ErroProgramado { get; init; }
        public bool EsperarCancelamento { get; init; }

        public async Task<string> EnviarTemplateAsync(
            string destinoE164,
            string templateId,
            IReadOnlyList<string> variaveis,
            CancellationToken cancellationToken)
        {
            Chamadas++;
            DestinoE164 = destinoE164;
            TemplateId = templateId;
            Variaveis = variaveis;

            if (EsperarCancelamento)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            if (ErroProgramado is not null)
                throw ErroProgramado;

            return ProvedorId;
        }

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

    private static TwilioWhatsAppEmergenciaService CriarServico(
        TransporteFake transporte, WhatsAppEmergenciaOptions? options = null) =>
        new(options ?? Options, transporte,
            Mock.Of<ILogger<TwilioWhatsAppEmergenciaService>>());

    // ── Sucesso ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Acionamento_ComTransporteOk_DeveEnviarTemplateDoContato()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "(11) 98765-4321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Enviado);
        resultado.ProvedorId.Should().Be(transporte.ProvedorId);
        resultado.Erro.Should().BeNull();
        transporte.Chamadas.Should().Be(1);
        transporte.DestinoE164.Should().Be("+5511987654321");
        transporte.TemplateId.Should().Be("HXtemplate-contato");
        // {{1}} e {{2}} são o nome: o texto aprovado cita o nome duas vezes
        transporte.Variaveis.Should().Equal("Maria", "Maria");
    }

    [Fact]
    public async Task AvisoUsuario_ComTransporteOk_DeveEnviarTemplateSemVariaveis()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAvisoUsuarioAsync("11987654321", "Maria");

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Enviado);
        transporte.DestinoE164.Should().Be("+5511987654321");
        transporte.TemplateId.Should().Be("HXtemplate-aviso-usuario");
        transporte.Variaveis.Should().BeEmpty();
    }

    [Fact]
    public async Task Retorno_ComTransporteOk_DeveEnviarNomeEData()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarRetornoContatoAsync(
            "+55 11 98765-4321", "Maria", new DateOnly(2026, 12, 31));

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Enviado);
        transporte.TemplateId.Should().Be("HXtemplate-retorno");
        transporte.Variaveis.Should().Equal("Maria", "31/12/2026");
    }

    [Fact]
    public void Templates_DevemSerOsTextosAprovadosLiterais()
    {
        TemplatesWhatsAppEmergencia.TextoAcionamentoContato("Maria").Should().Be(
            "ProvaVida: Maria não faz check-in há mais de 48 horas e não respondeu " +
            "aos lembretes do aplicativo. Você é o contato de emergência dele(a). " +
            "Por favor, tente falar com Maria ou verificar se está tudo bem.");
        TemplatesWhatsAppEmergencia.TextoAvisoUsuario.Should().Be(
            "ProvaVida: não recebemos seu check-in há mais de 48 horas. " +
            "Se você está bem, abra o aplicativo e faça seu check-in. " +
            "Se não fizer em 6 horas, avisaremos seu contato de emergência.");
        TemplatesWhatsAppEmergencia.TextoRetornoContato(
                "Maria", new DateOnly(2026, 12, 31))
            .Should().Be(
                "ProvaVida: Maria voltou a fazer check-in hoje (31/12/2026). " +
                "Obrigado por estar por perto.");
    }

    // ── Normalização E.164 ─────────────────────────────────────────────────

    [Theory]
    [InlineData("11987654321", "+5511987654321")]
    [InlineData("(11) 98765-4321", "+5511987654321")]
    [InlineData("+55 11 98765-4321", "+5511987654321")]
    [InlineData("5511987654321", "+5511987654321")]
    [InlineData("005511987654321", "+5511987654321")]
    [InlineData("1134567890", "+551134567890")]
    [InlineData(" 21 99876-5432 ", "+5521998765432")]
    public void Normalizar_ComNumeroBrasileiro_DevePrefixar55(
        string entrada, string esperado)
    {
        TelefoneE164.TryNormalizar(entrada, out var e164).Should().BeTrue();
        e164.Should().Be(esperado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("98765-4321")]          // sem DDD
    [InlineData("11887654321")]         // 11 dígitos sem o 9 do celular
    [InlineData("01987654321")]         // DDD inválido
    [InlineData("+1 415 555 0132")]     // outro país: cadastro é brasileiro
    [InlineData("abcdefghij")]
    [InlineData("119876543210")]        // dígitos demais
    public void Normalizar_ComNumeroInvalido_DeveRecusar(string? entrada)
    {
        TelefoneE164.TryNormalizar(entrada, out _).Should().BeFalse();
    }

    // ── Falha do provedor / destino / timeout ──────────────────────────────

    [Fact]
    public async Task Acionamento_ComFalhaDoProvedor_DeveDevolverFalhouSemLancar()
    {
        var transporte = new TransporteFake
        {
            ErroProgramado = new InvalidOperationException(
                "Twilio recusou o envio (HTTP 400): código 63016: template não aprovado")
        };
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Falhou);
        resultado.ProvedorId.Should().BeNull();
        resultado.Erro.Should().Contain("63016");
        resultado.Erro.Should().NotContain(Options.AuthToken);
    }

    [Fact]
    public async Task Acionamento_ComDestinoInvalido_DeveFalharSemTocarRede()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "123", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Falhou);
        transporte.Chamadas.Should().Be(0);
    }

    [Fact]
    public async Task Envio_QueEstouraTimeout_DeveDevolverFalhou()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte, Options with { TimeoutSegundos = 1 });

        var resultado = await servico.EnviarAvisoUsuarioAsync("11987654321", "Maria");

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Falhou);
        resultado.Erro.Should().Contain("Timeout");
    }

    [Fact]
    public async Task Envio_CanceladoPeloChamador_DevePropagarCancelamento()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var acao = () => servico.EnviarAvisoUsuarioAsync(
            "11987654321", "Maria", cts.Token);

        await acao.Should().ThrowAsync<OperationCanceledException>();
    }

    // ── Canal desativado ───────────────────────────────────────────────────

    [Fact]
    public async Task Desativado_DeveDevolverDesativadoNosTresEnvios()
    {
        var servico = new WhatsAppEmergenciaDesativadoService(
            Mock.Of<ILogger<WhatsAppEmergenciaDesativadoService>>());

        var acionamento = await servico.EnviarAcionamentoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 29));
        var aviso = await servico.EnviarAvisoUsuarioAsync("11987654321", "Maria");
        var retorno = await servico.EnviarRetornoContatoAsync(
            "11987654321", "Maria", new DateOnly(2026, 12, 31));

        acionamento.Status.Should().Be(StatusEnvioWhatsApp.Desativado);
        aviso.Status.Should().Be(StatusEnvioWhatsApp.Desativado);
        retorno.Status.Should().Be(StatusEnvioWhatsApp.Desativado);
    }

    // ── Configuração TWILIO_* ──────────────────────────────────────────────

    private static Dictionary<string, string?> VariaveisCompletas() => new()
    {
        ["TWILIO_ACCOUNT_SID"] = "AC00000000000000000000000000000000",
        ["TWILIO_AUTH_TOKEN"] = "auth-token",
        ["TWILIO_WHATSAPP_FROM"] = "(11) 99999-0000",
        ["TWILIO_WHATSAPP_TEMPLATE_CONTATO"] = "HXcontato",
        ["TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO"] = "HXaviso",
        ["TWILIO_WHATSAPP_TEMPLATE_RETORNO"] = "HXretorno"
    };

    [Fact]
    public void Options_ComTodasVariaveis_DeveMontarConfiguracao()
    {
        var variaveis = VariaveisCompletas();

        var options = WhatsAppEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+5511999990000");
        options.TemplateAcionamentoContato.Should().Be("HXcontato");
        options.TimeoutSegundos.Should().Be(30);
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemVariaveis_DeveDevolverNullListandoNomes()
    {
        var options = WhatsAppEmergenciaOptions.TryCreate(_ => null, out var faltantes);

        options.Should().BeNull();
        faltantes.Should().BeEquivalentTo(
            WhatsAppEmergenciaOptions.VariaveisObrigatorias);
    }

    [Fact]
    public void Options_SemTemplate_DeveMontarParaTextoLivre()
    {
        // Como a backup-original: sem template aprovado o canal ativa
        // e manda o texto aprovado em texto livre (Body).
        var variaveis = VariaveisCompletas();
        variaveis.Remove("TWILIO_WHATSAPP_TEMPLATE_CONTATO");
        variaveis.Remove("TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO");
        variaveis.Remove("TWILIO_WHATSAPP_TEMPLATE_RETORNO");

        var options = WhatsAppEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.TemplateAcionamentoContato.Should().BeNull();
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_NomesAntigosERemetenteSandbox_DeveMontar()
    {
        // /etc/provavida/env da backup-original: Twilio__* e remetente
        // sandbox internacional com prefixo whatsapp:.
        var variaveis = new Dictionary<string, string?>
        {
            ["Twilio__AccountSid"] = "AC00000000000000000000000000000000",
            ["Twilio__AuthToken"] = "auth-token",
            ["Twilio__FromWhatsApp"] = "whatsapp:+14155238886"
        };

        var options = WhatsAppEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.RemetenteE164.Should().Be("+14155238886");
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public async Task Acionamento_SemTemplate_DeveEnviarTextoLivreAprovado()
    {
        var transporte = new TransporteFake();
        var semTemplate = Options with
        {
            TemplateAcionamentoContato = null,
            TemplateAvisoUsuario = null,
            TemplateRetornoContato = null
        };
        var servico = CriarServico(transporte, semTemplate);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "(11) 98765-4321", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Enviado);
        transporte.TemplateId.Should().BeNull();
        transporte.Texto.Should().Be(
            TemplatesWhatsAppEmergencia.TextoAcionamentoContato("Maria"));
    }

    [Fact]
    public async Task Teste_SemTemplate_DeveEnviarTextoLivreDeTeste()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte, Options with
        {
            TemplateTeste = null
        });

        var resultado = await servico.EnviarTesteAsync("11987654321");

        resultado.Status.Should().Be(StatusEnvioWhatsApp.Enviado);
        transporte.Texto.Should().Be(TemplatesTesteEnvio.TextoWhatsApp);
    }

    [Fact]
    public void Options_ComRemetenteInvalido_DeveDevolverNull()
    {
        var variaveis = VariaveisCompletas();
        variaveis["TWILIO_WHATSAPP_FROM"] = "123";

        var options = WhatsAppEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle(
            f => f.StartsWith("TWILIO_WHATSAPP_FROM"));
    }

    // ── Máscara de destino para log ────────────────────────────────────────

    [Theory]
    [InlineData("+5511987654321", "+55 (11) *****-4321")]
    [InlineData("11987654321", "+55 (11) *****-4321")]
    [InlineData("123", "***")]
    public void MascararDestino_DeveEsconderMeioDoNumero(
        string destino, string esperado)
    {
        TwilioWhatsAppEmergenciaService.MascararDestino(destino)
            .Should().Be(esperado);
    }
}
