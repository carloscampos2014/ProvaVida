using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>Unitários do filtro/máscara da 8.3 (RF-803).</summary>
public class AdminNotificacoes83Tests
{
    [Fact]
    public void Filtro_NormalizaLimitesEEstado()
    {
        var f = new FiltroNotificacoesAdmin
        {
            Estado = " Disparado ", Pagina = 0, TamanhoPagina = 9999,
        }.Normalizar();
        f.Estado.Should().Be("disparado");
        f.Pagina.Should().Be(1);
        f.TamanhoPagina.Should().Be(FiltroNotificacoesAdmin.TamanhoPaginaMaximo);
        new FiltroNotificacoesAdmin().Normalizar().TamanhoPagina
            .Should().Be(FiltroNotificacoesAdmin.TamanhoPaginaPadrao);
    }

    [Fact]
    public void Filtro_EstadoDesconhecidoEPeriodoInvertidoLancam()
    {
        FluentActions.Invoking(() =>
            new FiltroNotificacoesAdmin { Estado = "x" }.Normalizar())
            .Should().Throw<ArgumentException>();
        var agora = DateTimeOffset.UtcNow;
        FluentActions.Invoking(() => new FiltroNotificacoesAdmin
            { De = agora, Ate = agora }.Normalizar())
            .Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("joao@teste.com", "j***@teste.com")]
    [InlineData("+5511988887777", "+55 (11) *****-7777")]
    [InlineData("11988887777", "(11) *****-7777")]
    [InlineData("lixo", "***")]
    public void Mascara_NuncaDevolveIntegral(string destino, string esperado) =>
        MascaraAdmin.Mascarar(destino).Should().Be(esperado);
}
