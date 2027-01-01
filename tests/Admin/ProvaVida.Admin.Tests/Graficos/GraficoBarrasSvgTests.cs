using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Graficos;

namespace ProvaVida.Admin.Tests.Graficos;

/// <summary>Unitários da geometria pura do SVG (RF-808.5).</summary>
public class GraficoBarrasSvgTests
{
    private static PontoSerieDiaria Ponto(int dia, int valor) =>
        new(new DateOnly(2027, 1, dia), valor);

    [Fact]
    public void CalcularBarras_SerieVazia_DevolveVazia()
    {
        GraficoBarrasSvg.CalcularBarras([]).Should().BeEmpty();
    }

    [Fact]
    public void CalcularBarras_SerieTodaZero_AlturaZeroSemDividirPorZero()
    {
        var barras = GraficoBarrasSvg.CalcularBarras([Ponto(1, 0), Ponto(2, 0)]);

        barras.Should().HaveCount(2);
        barras.Should().OnlyContain(b => b.Altura == 0 && b.Y == GraficoBarrasSvg.AlturaPadrao);
    }

    [Fact]
    public void CalcularBarras_UmPonto_OcupaLarguraUtil()
    {
        var barras = GraficoBarrasSvg.CalcularBarras([Ponto(1, 5)]);

        barras.Should().ContainSingle();
        barras[0].Altura.Should().Be(GraficoBarrasSvg.AlturaPadrao);
        barras[0].Largura.Should().BeGreaterThan(GraficoBarrasSvg.LarguraPadrao / 2);
    }

    [Fact]
    public void CalcularBarras_EscalaPeloMaximo()
    {
        var barras = GraficoBarrasSvg.CalcularBarras([Ponto(1, 10), Ponto(2, 5), Ponto(3, 0)]);

        barras[0].Altura.Should().Be(GraficoBarrasSvg.AlturaPadrao);
        barras[1].Altura.Should().Be(GraficoBarrasSvg.AlturaPadrao / 2);
        barras[1].Y.Should().Be(GraficoBarrasSvg.AlturaPadrao / 2);
        barras[2].Altura.Should().Be(0);
        barras.Select(b => b.X).Should().BeInAscendingOrder();
    }

    [Theory]
    [InlineData("joao@teste.com", "j***@teste.com")]
    [InlineData("11988887777", "(11) *****-7777")]
    [InlineData("+5511988887777", "+55 (11) *****-7777")]
    [InlineData("lixo", "***")]
    [InlineData(null, "***")]
    [InlineData("", "***")]
    public void MascaraAdmin_MascaraComoNaFase7(string? valor, string esperado)
    {
        MascaraAdmin.Mascarar(valor).Should().Be(esperado);
    }

    [Fact]
    public void FiltroUsuarios_NormalizaPaginaTamanhoEBusca()
    {
        var filtro = new FiltroUsuariosAdmin
        {
            Busca = "  ana  ",
            Pagina = 0,
            TamanhoPagina = 10_000,
        }.Normalizar();

        filtro.Busca.Should().Be("ana");
        filtro.Pagina.Should().Be(1);
        filtro.TamanhoPagina.Should().Be(FiltroUsuariosAdmin.TamanhoPaginaMaximo);

        new FiltroUsuariosAdmin { Busca = "   " }.Normalizar().Busca.Should().BeNull();
        new FiltroUsuariosAdmin { Pagina = 3, TamanhoPagina = 50 }.Deslocamento.Should().Be(100);
    }
}
