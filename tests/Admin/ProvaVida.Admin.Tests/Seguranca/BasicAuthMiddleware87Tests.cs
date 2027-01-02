using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ProvaVida.Admin.Web.Middleware;

namespace ProvaVida.Admin.Tests.Seguranca;

/// <summary>
/// Testes do Basic Auth (8.7, RF-801/RF-807.2): sem credencial, errada
/// ou sem variáveis configuradas devolve 401 e não chama o próximo;
/// certa passa; bypass só nos paths de infraestrutura do Blazor, com
/// fronteira ("/_blazor-malicioso" não passa). A senha nunca aparece na
/// resposta. As variáveis de ambiente são do processo: a coleção roda
/// sem paralelismo e restaura o valor anterior.
/// </summary>
[Collection(BasicAuthCollection87.Nome)]
public class BasicAuthMiddleware87Tests : IDisposable
{
    private const string Usuario = "carlos-admin";
    private const string Senha = "senha-de-teste-87";

    private readonly string? _usuarioAnterior =
        Environment.GetEnvironmentVariable("ADMIN_USUARIO");
    private readonly string? _senhaAnterior =
        Environment.GetEnvironmentVariable("ADMIN_SENHA");

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("ADMIN_USUARIO", _usuarioAnterior);
        Environment.SetEnvironmentVariable("ADMIN_SENHA", _senhaAnterior);
        Environment.SetEnvironmentVariable("Admin__Usuario", null);
        Environment.SetEnvironmentVariable("Admin__Senha", null);
    }

    private static void Configurar(string? usuario, string? senha)
    {
        Environment.SetEnvironmentVariable("ADMIN_USUARIO", usuario);
        Environment.SetEnvironmentVariable("ADMIN_SENHA", senha);
    }

    private static async Task<(int Status, bool ChamouProximo, string Corpo, string? WwwAuthenticate)>
        ExecutarAsync(string path, string? authorization = null)
    {
        var chamouProximo = false;
        var middleware = new BasicAuthMiddleware(
            _ =>
            {
                chamouProximo = true;
                return Task.CompletedTask;
            },
            NullLogger<BasicAuthMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (authorization is not null)
            context.Request.Headers.Authorization = authorization;
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var corpo = await new StreamReader(context.Response.Body).ReadToEndAsync();
        return (
            context.Response.StatusCode,
            chamouProximo,
            corpo,
            context.Response.Headers.WWWAuthenticate.ToString());
    }

    private static string Basic(string usuario, string senha) =>
        "Basic " + Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{usuario}:{senha}"));

    [Fact]
    public async Task SemCredencial_Devolve401ENaoChamaProximo()
    {
        Configurar(Usuario, Senha);

        var (status, chamou, _, wwwAuthenticate) = await ExecutarAsync("/usuarios");

        status.Should().Be(StatusCodes.Status401Unauthorized);
        chamou.Should().BeFalse();
        wwwAuthenticate.Should().Contain("Basic");
    }

    [Theory]
    [InlineData(Usuario, "senha-errada")]
    [InlineData("outro-usuario", Senha)]
    [InlineData("", "")]
    public async Task CredencialErrada_Devolve401SemVazarSenha(
        string usuario, string senha)
    {
        Configurar(Usuario, Senha);

        var (status, chamou, corpo, _) =
            await ExecutarAsync("/", Basic(usuario, senha));

        status.Should().Be(StatusCodes.Status401Unauthorized);
        chamou.Should().BeFalse();
        corpo.Should().NotContain(Senha);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(Usuario, null)]
    [InlineData(null, Senha)]
    [InlineData("", "")]
    [InlineData("  ", "  ")]
    public async Task SemVariaveisConfiguradas_FechadoMesmoComCredencial(
        string? usuario, string? senha)
    {
        Configurar(usuario, senha);

        var (status, chamou, _, _) =
            await ExecutarAsync("/", Basic(Usuario, Senha));

        status.Should().Be(StatusCodes.Status401Unauthorized);
        chamou.Should().BeFalse();
    }

    [Fact]
    public async Task CredencialCerta_Passa()
    {
        Configurar(Usuario, Senha);

        var (status, chamou, _, _) =
            await ExecutarAsync("/usuarios", Basic(Usuario, Senha));

        chamou.Should().BeTrue();
        status.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task SenhaComDoisPontos_Passa()
    {
        Configurar(Usuario, "senha:com:dois-pontos");

        var (_, chamou, _, _) =
            await ExecutarAsync("/", Basic(Usuario, "senha:com:dois-pontos"));

        chamou.Should().BeTrue();
    }

    [Theory]
    [InlineData("Bearer token-qualquer")]
    [InlineData("Basic nao-e-base64!!")]
    [InlineData("Basic ")]
    public async Task HeaderInvalido_Devolve401(string authorization)
    {
        Configurar(Usuario, Senha);

        var (status, chamou, _, _) = await ExecutarAsync("/", authorization);

        status.Should().Be(StatusCodes.Status401Unauthorized);
        chamou.Should().BeFalse();
    }

    [Theory]
    [InlineData("/_framework/blazor.web.js")]
    [InlineData("/_blazor")]
    [InlineData("/_blazor/negotiate")]
    [InlineData("/_content/ProvaVida.Admin.Web/app.css")]
    [InlineData("/favicon.ico")]
    [InlineData("/not-found")]
    public async Task Bypass_InfraestruturaBlazor_PassaSemCredencial(string path)
    {
        Configurar(Usuario, Senha);

        var (_, chamou, _, _) = await ExecutarAsync(path);

        chamou.Should().BeTrue();
    }

    [Theory]
    [InlineData("/_blazor-malicioso")]
    [InlineData("/_framework-malicioso/blazor.web.js")]
    [InlineData("/_content-malicioso/app.css")]
    [InlineData("/favicon.ico-malicioso")]
    [InlineData("/not-found-malicioso")]
    [InlineData("/usuarios")]
    [InlineData("/backup")]
    [InlineData("/testes-envio")]
    public async Task Bypass_ParecidoComInfraestrutura_NaoPassa(string path)
    {
        Configurar(Usuario, Senha);

        var (status, chamou, _, _) = await ExecutarAsync(path);

        status.Should().Be(StatusCodes.Status401Unauthorized);
        chamou.Should().BeFalse();
    }

    [Fact]
    public async Task Credencial_NomesAntigosDoEnv_Entram()
    {
        // /etc/provavida/env da backup-original: Admin__Usuario/Admin__Senha.
        Configurar(null, null);
        Environment.SetEnvironmentVariable("Admin__Usuario", Usuario);
        Environment.SetEnvironmentVariable("Admin__Senha", Senha);

        var (status, chamou, _, _) =
            await ExecutarAsync("/usuarios", Basic(Usuario, Senha));

        chamou.Should().BeTrue();
        status.Should().NotBe(StatusCodes.Status401Unauthorized);
    }

}

/// <summary>Coleção sem paralelismo: os testes mexem em variável de ambiente do processo.</summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class BasicAuthCollection87
{
    public const string Nome = "BasicAuth87";
}
