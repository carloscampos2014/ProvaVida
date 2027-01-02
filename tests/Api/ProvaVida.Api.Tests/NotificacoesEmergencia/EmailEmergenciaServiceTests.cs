using System.Net.Mail;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes da task 7.1 (canal de e-mail da Fase 7) com transporte fake:
/// nenhum e-mail real é enviado (RF-708.4).
/// </summary>
public class EmailEmergenciaServiceTests
{
    private static readonly EmailEmergenciaOptions Options =
        new("smtp.gmail.com", 587, "provavida@example.com", "app-password-de-teste");

    /// <summary>Transporte fake que registra a chamada e devolve o programado.</summary>
    private sealed class TransporteFake : ITransporteEmail
    {
        public int Chamadas { get; private set; }
        public string? Destino { get; private set; }
        public string? Assunto { get; private set; }
        public string? Corpo { get; private set; }
        public Exception? ErroProgramado { get; init; }
        public bool EsperarCancelamento { get; init; }

        public async Task EnviarAsync(
            string destino, string assunto, string corpo, CancellationToken cancellationToken)
        {
            Chamadas++;
            Destino = destino;
            Assunto = assunto;
            Corpo = corpo;

            if (EsperarCancelamento)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            if (ErroProgramado is not null)
                throw ErroProgramado;
        }
    }

    private static GmailSmtpEmailEmergenciaService CriarServico(
        TransporteFake transporte, EmailEmergenciaOptions? options = null) =>
        new(options ?? Options, transporte,
            Mock.Of<ILogger<GmailSmtpEmailEmergenciaService>>());

    // ── Sucesso ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Acionamento_ComTransporteOk_DeveEnviarTemplateAprovado()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "contato@example.com", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioEmail.Enviado);
        resultado.Erro.Should().BeNull();
        transporte.Chamadas.Should().Be(1);
        transporte.Destino.Should().Be("contato@example.com");
        transporte.Assunto.Should().Be(
            "ProvaVida — Maria está há mais de 48 horas sem fazer check-in");
        transporte.Corpo.Should().Contain("29/12/2026");
        transporte.Corpo.Should().Contain("contato de emergência");
    }

    [Fact]
    public async Task AvisoUsuario_ComTransporteOk_DeveEnviarTextoAprovado()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAvisoUsuarioAsync("maria@example.com", "Maria");

        resultado.Status.Should().Be(StatusEnvioEmail.Enviado);
        transporte.Assunto.Should().Be(
            "ProvaVida: não recebemos seu check-in há mais de 48 horas");
        transporte.Corpo.Should().Contain(
            "Se não fizer em 6 horas, avisaremos seu contato de emergência.");
    }

    [Fact]
    public async Task Retorno_ComTransporteOk_DeveEnviarTextoAprovado()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarRetornoContatoAsync(
            "contato@example.com", "Maria", new DateOnly(2026, 12, 31));

        resultado.Status.Should().Be(StatusEnvioEmail.Enviado);
        transporte.Corpo.Should().Be(
            "ProvaVida: Maria voltou a fazer check-in hoje (31/12/2026). " +
            "Obrigado por estar por perto.");
    }

    // ── Falha do provedor / destino / timeout ──────────────────────────────

    [Fact]
    public async Task Acionamento_ComFalhaDoProvedor_DeveDevolverFalhouSemLancar()
    {
        var transporte = new TransporteFake
        {
            ErroProgramado = new SmtpException("Servidor recusou a mensagem.")
        };
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "contato@example.com", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioEmail.Falhou);
        resultado.Erro.Should().Contain("SmtpException");
        resultado.Erro.Should().NotContain(Options.Senha);
    }

    [Fact]
    public async Task Acionamento_ComDestinoInvalido_DeveFalharSemTocarRede()
    {
        var transporte = new TransporteFake();
        var servico = CriarServico(transporte);

        var resultado = await servico.EnviarAcionamentoContatoAsync(
            "não-é-email", "Maria", new DateOnly(2026, 12, 29));

        resultado.Status.Should().Be(StatusEnvioEmail.Falhou);
        transporte.Chamadas.Should().Be(0);
    }

    [Fact]
    public async Task Envio_QueEstouraTimeout_DeveDevolverFalhou()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte, Options with { TimeoutSegundos = 1 });

        var resultado = await servico.EnviarAvisoUsuarioAsync("maria@example.com", "Maria");

        resultado.Status.Should().Be(StatusEnvioEmail.Falhou);
        resultado.Erro.Should().Contain("Timeout");
    }

    [Fact]
    public async Task Envio_CanceladoPeloChamador_DevePropagarCancelamento()
    {
        var transporte = new TransporteFake { EsperarCancelamento = true };
        var servico = CriarServico(transporte);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var acao = () => servico.EnviarAvisoUsuarioAsync(
            "maria@example.com", "Maria", cts.Token);

        await acao.Should().ThrowAsync<OperationCanceledException>();
    }

    // ── Canal desativado ───────────────────────────────────────────────────

    [Fact]
    public async Task Desativado_DeveDevolverDesativadoNosTresEnvios()
    {
        var servico = new EmailEmergenciaDesativadoService(
            Mock.Of<ILogger<EmailEmergenciaDesativadoService>>());

        var acionamento = await servico.EnviarAcionamentoContatoAsync(
            "contato@example.com", "Maria", new DateOnly(2026, 12, 29));
        var aviso = await servico.EnviarAvisoUsuarioAsync("maria@example.com", "Maria");
        var retorno = await servico.EnviarRetornoContatoAsync(
            "contato@example.com", "Maria", new DateOnly(2026, 12, 31));

        acionamento.Status.Should().Be(StatusEnvioEmail.Desativado);
        aviso.Status.Should().Be(StatusEnvioEmail.Desativado);
        retorno.Status.Should().Be(StatusEnvioEmail.Desativado);
    }

    // ── Configuração EMAIL_* ───────────────────────────────────────────────

    [Fact]
    public void Options_ComTodasVariaveis_DeveMontarConfiguracao()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["EMAIL_HOST"] = "smtp.gmail.com",
            ["EMAIL_PORT"] = "587",
            ["EMAIL_USUARIO"] = "provavida@example.com",
            ["EMAIL_SENHA"] = "app-password"
        };

        var options = EmailEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.Host.Should().Be("smtp.gmail.com");
        options.Porta.Should().Be(587);
        options.TimeoutSegundos.Should().Be(30);
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_SemVariaveis_DeveDevolverNullListandoNomes()
    {
        var options = EmailEmergenciaOptions.TryCreate(_ => null, out var faltantes);

        options.Should().BeNull();
        // Host/porta têm padrão Gmail; só usuário e senha são exigidos.
        faltantes.Should().BeEquivalentTo(["EMAIL_USUARIO", "EMAIL_SENHA"]);
    }

    [Fact]
    public void Options_SoUsuarioESenha_DeveUsarPadraoGmail()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["EMAIL_USUARIO"] = "provavida@example.com",
            ["EMAIL_SENHA"] = "app-password"
        };

        var options = EmailEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().NotBeNull();
        options!.Host.Should().Be("smtp.gmail.com");
        options.Porta.Should().Be(587);
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Options_NomesAntigos_DeveMontar()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["Email__Usuario"] = "provavida@example.com",
            ["Email__Senha"] = "app-password"
        };

        var options = EmailEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out _);

        options.Should().NotBeNull();
        options!.Usuario.Should().Be("provavida@example.com");
    }

    [Fact]
    public void Options_ComPortaInvalida_DeveDevolverNull()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["EMAIL_HOST"] = "smtp.gmail.com",
            ["EMAIL_PORT"] = "abc",
            ["EMAIL_USUARIO"] = "provavida@example.com",
            ["EMAIL_SENHA"] = "app-password"
        };

        var options = EmailEmergenciaOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome), out var faltantes);

        options.Should().BeNull();
        faltantes.Should().ContainSingle(f => f.StartsWith("EMAIL_PORT"));
    }

    // ── Máscara de destino para log ────────────────────────────────────────

    [Theory]
    [InlineData("maria@example.com", "m***@example.com")]
    [InlineData("sem-arroba", "***")]
    [InlineData("@example.com", "***")]
    public void MascararDestino_DeveEsconderParteLocal(string destino, string esperado)
    {
        GmailSmtpEmailEmergenciaService.MascararDestino(destino).Should().Be(esperado);
    }
}
