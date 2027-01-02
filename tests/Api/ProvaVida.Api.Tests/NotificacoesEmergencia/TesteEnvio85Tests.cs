using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Web.Controllers;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 8.5 (RF-805): endpoint interno fechado sem segredo,
/// segredo errado não envia, canal desativado nomeia as variáveis que
/// faltam, sucesso/falha com canais fake, trava de repetição e texto de
/// teste fixo identificando-se como teste. Nenhum envio real.
/// </summary>
public class TesteEnvio85Tests
{
    private sealed class RelogioFake : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } =
            new(2027, 1, 1, 21, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private sealed class RepositorioFake : ITestesEnvioRepository
    {
        public List<ResultadoTesteEnvio> Registrados { get; } = [];

        public Task RegistrarAsync(
            ResultadoTesteEnvio resultado,
            CancellationToken cancellationToken = default)
        {
            Registrados.Add(resultado);
            return Task.CompletedTask;
        }
    }

    private sealed class Cenario
    {
        public Mock<IEmailEmergenciaService> Email { get; } = new();
        public Mock<IWhatsAppEmergenciaService> WhatsApp { get; } = new();
        public Mock<ISmsEmergenciaService> Sms { get; } = new();
        public Mock<ILigacaoEmergenciaService> Ligacao { get; } = new();
        public RepositorioFake Repo { get; } = new();
        public RelogioFake Relogio { get; } = new();

        public TesteEnvioService Servico => new(
            Email.Object, WhatsApp.Object, Sms.Object, Ligacao.Object,
            Repo, Relogio, Mock.Of<ILogger<TesteEnvioService>>());

        public TesteEnvioInternoController Controller(string? segredo)
        {
            var controller = new TesteEnvioInternoController(
                Servico,
                new TesteEnvioInternoOptions(segredo),
                Mock.Of<ILogger<TesteEnvioInternoController>>())
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext(),
                },
            };
            return controller;
        }
    }

    private static void ComSegredo(
        TesteEnvioInternoController controller, string segredo) =>
        controller.Request.Headers[TesteEnvioInternoOptions.HeaderSegredo] =
            segredo;

    [Fact]
    public async Task Endpoint_SemSegredoConfigurado_Fecha404ENaoEnvia()
    {
        var c = new Cenario();
        var controller = c.Controller(segredo: null);
        ComSegredo(controller, "qualquer");

        var resposta = await controller.Disparar(
            new TesteEnvioRequest("email", "carlos@teste.com"),
            CancellationToken.None);

        resposta.Should().BeOfType<NotFoundResult>();
        c.Email.Verify(
            e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        c.Repo.Registrados.Should().BeEmpty();
    }

    [Fact]
    public async Task Endpoint_SegredoErrado_401ENaoEnvia()
    {
        var c = new Cenario();
        var controller = c.Controller("segredo-certo");
        ComSegredo(controller, "segredo-errado");

        var resposta = await controller.Disparar(
            new TesteEnvioRequest("sms", "11988887777"),
            CancellationToken.None);

        resposta.Should().BeOfType<UnauthorizedObjectResult>();
        c.Sms.Verify(
            e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        c.Repo.Registrados.Should().BeEmpty();
    }

    [Fact]
    public async Task Endpoint_SegredoCerto_EnviaERegistraMascarado()
    {
        var c = new Cenario();
        c.Email.Setup(e => e.EnviarTesteAsync(
                "carlos@teste.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoEnvioEmail.Enviado());
        var controller = c.Controller("segredo-certo");
        ComSegredo(controller, "segredo-certo");

        var resposta = await controller.Disparar(
            new TesteEnvioRequest("email", "carlos@teste.com"),
            CancellationToken.None);

        var ok = resposta.Should().BeOfType<OkObjectResult>().Subject;
        var resultado = ok.Value.Should()
            .BeOfType<ResultadoTesteEnvio>().Subject;
        resultado.Status.Should().Be("enviado");
        resultado.DestinoMascarado.Should().Be("c***@teste.com");
        c.Repo.Registrados.Should().ContainSingle()
            .Which.DestinoMascarado.Should().Be("c***@teste.com");
    }

    [Fact]
    public async Task Servico_CanalDesativado_NomeiaVariaveisQueFaltam()
    {
        var c = new Cenario();
        c.WhatsApp.Setup(e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoEnvioWhatsApp.Desativado(
                ["TWILIO_WHATSAPP_TEMPLATE_TESTE"]));

        var resultado = await c.Servico.DispararAsync(
            "whatsapp", "11988887777");

        resultado.Status.Should().Be("desativado");
        resultado.Erro.Should().Contain("TWILIO_WHATSAPP_TEMPLATE_TESTE");
        resultado.DestinoMascarado.Should().Be("(11) *****-7777");
        c.Repo.Registrados.Should().ContainSingle();
    }

    [Fact]
    public async Task Servico_FalhaDoCanal_ViraResultadoTipado()
    {
        var c = new Cenario();
        c.Sms.Setup(e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoEnvioSms.Falhou("Twilio recusou"));

        var resultado = await c.Servico.DispararAsync("sms", "11988887777");

        resultado.Status.Should().Be("falhou");
        resultado.Erro.Should().Be("Twilio recusou");
    }

    [Fact]
    public async Task Servico_LigacaoNaoAtendida_StatusProprio()
    {
        var c = new Cenario();
        c.Ligacao.Setup(e => e.LigarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoLigacaoEmergencia.NaoAtendida(
                "CA999", "Não atendeu."));

        var resultado = await c.Servico.DispararAsync(
            "ligacao", "11988887777");

        resultado.Status.Should().Be("nao_atendida");
        resultado.ProvedorId.Should().Be("CA999");
    }

    [Fact]
    public async Task Servico_RepetidoNaJanela_NaoEnviaDeNovo()
    {
        var c = new Cenario();
        c.Sms.Setup(e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoEnvioSms.Enviado("SM1"));
        var servico = c.Servico;

        var primeiro = await servico.DispararAsync("sms", "11988887777");
        c.Relogio.Agora = c.Relogio.Agora.AddSeconds(30);
        var repetido = await servico.DispararAsync("sms", "11988887777");

        repetido.Should().Be(primeiro);
        c.Sms.Verify(
            e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
        c.Repo.Registrados.Should().ContainSingle();

        // Passada a janela, dispara de novo.
        c.Relogio.Agora = c.Relogio.Agora.AddSeconds(31);
        await servico.DispararAsync("sms", "11988887777");
        c.Sms.Verify(
            e => e.EnviarTesteAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task Servico_CanalDesconhecidoOuDestinoVazio_Lanca()
    {
        var c = new Cenario();
        await FluentActions.Invoking(() =>
                c.Servico.DispararAsync("pombo", "11988887777"))
            .Should().ThrowAsync<ArgumentException>();
        await FluentActions.Invoking(() =>
                c.Servico.DispararAsync("sms", "  "))
            .Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void TextosDeTeste_IdentificamSeComoTeste()
    {
        TemplatesTesteEnvio.AssuntoEmail.Should().Contain("teste");
        TemplatesTesteEnvio.CorpoEmail.Should()
            .Contain("mensagem de teste").And.Contain("Não é uma emergência");
        TemplatesTesteEnvio.TextoWhatsApp.Should()
            .Contain("mensagem de teste").And.Contain("Não é uma emergência");
        TemplatesTesteEnvio.TextoSms.Should()
            .Contain("teste").And.Contain("Não é uma emergência");
        TemplatesTesteEnvio.TextoLigacao.Should()
            .Contain("ligação de teste").And.Contain("Não é uma emergência");
        TemplatesTesteEnvio.TwimlLigacao().Should()
            .Contain("pt-BR").And.NotContain("loop");
        // Nunca o texto de emergência aprovado.
        TemplatesTesteEnvio.TextoWhatsApp.Should()
            .NotContain("não faz check-in");
    }

    [Fact]
    public void Options_SemSegredoExplicito_DerivaDaSenhaDoAdmin()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["ADMIN_SENHA"] = "senha-admin-teste"
        };

        var options = TesteEnvioInternoOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome));

        // Mesmo derivado que o Admin calcula (fórmula compartilhada);
        // a senha em si nunca vai no header.
        options.Segredo.Should().Be("46f051d75320af22d129d673d79c089fddadde8f7a780317542cbda5b1e93696");
        options.Segredo.Should().NotBe("senha-admin-teste");
    }

    [Fact]
    public void Options_SegredoExplicito_TemPrecedencia()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["ADMIN_TESTE_ENVIO_SEGREDO"] = "explicito",
            ["ADMIN_SENHA"] = "senha-admin-teste"
        };

        TesteEnvioInternoOptions.TryCreate(
                nome => variaveis.GetValueOrDefault(nome))
            .Segredo.Should().Be("explicito");
    }

    [Fact]
    public void Options_SemNada_Fecha()
    {
        TesteEnvioInternoOptions.TryCreate(_ => null)
            .Segredo.Should().BeNull();
    }

    [Theory]
    [InlineData("segredo", "segredo", true)]
    [InlineData("segredo", "outro", false)]
    [InlineData("", "segredo", false)]
    [InlineData(null, "segredo", false)]
    public void SegredoConfere_SoIgualPassa(
        string? apresentado, string esperado, bool confere) =>
        TesteEnvioInternoController.SegredoConfere(apresentado, esperado)
            .Should().Be(confere);
}
