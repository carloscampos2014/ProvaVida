using System.Net;
using System.Text;
using FluentAssertions;
using ProvaVida.Admin.Infrastructure.Queries;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Unitários da 8.5 no Admin (RF-805): cliente do endpoint interno com
/// HttpMessageHandler fake — sem configuração devolve desativado nomeando
/// as variáveis, sucesso devolve o resultado tipado mascarado, 401/404 da
/// API viram mensagem acionável sem segredo. Nenhuma chamada real.
/// </summary>
public class AdminTestesEnvio85Tests
{
    private sealed class HandlerFake : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Corpo { get; set; } = "{}";
        public HttpRequestMessage? UltimoPedido { get; private set; }
        public string? UltimoCorpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            UltimoPedido = request;
            UltimoCorpo = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(
                    Corpo, Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task SemConfiguracao_DesativadoNomeandoVariaveis()
    {
        var handler = new HandlerFake();
        var cliente = new AdminTesteEnvioClient(
            new HttpClient(handler),
            new AdminTesteEnvioOptions(null, null));

        var resultado = await cliente.DispararAsync(
            "email", "carlos@teste.com");

        resultado.Success.Should().BeTrue(resultado.MessageErro);
        resultado.Data!.Status.Should().Be("desativado");
        resultado.Data.Erro.Should()
            .Contain("PROVAVIDA_API_URL")
            .And.Contain("ADMIN_TESTE_ENVIO_SEGREDO");
        resultado.Data.DestinoMascarado.Should().Be("c***@teste.com");
        handler.UltimoPedido.Should().BeNull();
    }

    [Fact]
    public async Task Sucesso_MandaSegredoNoHeaderEDevolveTipado()
    {
        var handler = new HandlerFake
        {
            Corpo = """
                {"canal":"sms","status":"enviado",
                 "destinoMascarado":"(11) *****-7777",
                 "provedorId":"SM1","erro":null,
                 "criadoEm":"2027-01-01T21:00:00Z"}
                """,
        };
        var cliente = new AdminTesteEnvioClient(
            new HttpClient(handler),
            new AdminTesteEnvioOptions("http://localhost:5000", "segredo-x"));

        var resultado = await cliente.DispararAsync("sms", "11988887777");

        resultado.Success.Should().BeTrue(resultado.MessageErro);
        resultado.Data!.Status.Should().Be("enviado");
        resultado.Data.DestinoMascarado.Should().Be("(11) *****-7777");
        handler.UltimoPedido!.RequestUri!.ToString()
            .Should().Be("http://localhost:5000/interno/testes-envio");
        handler.UltimoPedido.Headers
            .GetValues(AdminTesteEnvioOptions.HeaderSegredo)
            .Should().ContainSingle().Which.Should().Be("segredo-x");
        handler.UltimoCorpo.Should().Contain("11988887777");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "recusou o segredo")]
    [InlineData(HttpStatusCode.NotFound, "fechado na API")]
    public async Task ErroDaApi_MensagemAcionavelSemSegredo(
        HttpStatusCode status, string trecho)
    {
        var handler = new HandlerFake { Status = status, Corpo = "{}" };
        var cliente = new AdminTesteEnvioClient(
            new HttpClient(handler),
            new AdminTesteEnvioOptions("http://localhost:5000", "segredo-x"));

        var resultado = await cliente.DispararAsync("email", "a@teste.com");

        resultado.Success.Should().BeFalse();
        resultado.MessageErro.Should().Contain(trecho);
        resultado.MessageErro.Should().NotContain("segredo-x");
    }

    [Fact]
    public void Options_SemSegredoExplicito_DerivaIgualAApi()
    {
        var variaveis = new Dictionary<string, string?>
        {
            ["ADMIN_SENHA"] = "senha-admin-teste"
        };

        var options = AdminTesteEnvioOptions.TryCreate(
            nome => variaveis.GetValueOrDefault(nome));

        // Mesmo derivado esperado no teste da API: os dois lados conferem
        // sem secret nova e sem mandar a senha do Admin no header.
        options.Segredo.Should().Be("46f051d75320af22d129d673d79c089fddadde8f7a780317542cbda5b1e93696");
        options.ApiUrl.Should().Be("http://localhost:5001");
        options.Faltantes.Should().BeEmpty();
    }
}
