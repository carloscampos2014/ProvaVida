using System.Globalization;
using ProvaVida.Admin.Application.Dtos;

namespace ProvaVida.Admin.Application.Graficos;

/// <summary>Uma barra já posicionada do gráfico (coordenadas do viewBox).</summary>
public sealed record BarraGrafico(
    DateOnly Dia, int Valor, double X, double Y, double Largura, double Altura);

/// <summary>
/// Geometria pura do gráfico de barras em SVG próprio (RF-808.5): pontos →
/// coordenadas, sem biblioteca e sem JavaScript. Testável como função pura;
/// o componente Blazor só emite o SVG com estas barras.
/// </summary>
public static class GraficoBarrasSvg
{
    public const double LarguraPadrao = 720;
    public const double AlturaPadrao = 160;

    /// <summary>
    /// Calcula as barras de uma série. Série vazia devolve lista vazia;
    /// série toda zero devolve barras de altura zero sobre o eixo (nunca
    /// divisão por zero); um ponto só ocupa a largura útil.
    /// </summary>
    public static IReadOnlyList<BarraGrafico> CalcularBarras(
        IReadOnlyList<PontoSerieDiaria> pontos,
        double largura = LarguraPadrao,
        double altura = AlturaPadrao)
    {
        if (pontos.Count == 0)
            return [];

        var maximo = Math.Max(1, pontos.Max(p => p.Valor));
        var passo = largura / pontos.Count;
        var larguraBarra = Math.Max(1, passo * 0.8);
        var margem = (passo - larguraBarra) / 2;

        var barras = new List<BarraGrafico>(pontos.Count);
        for (var i = 0; i < pontos.Count; i++)
        {
            var alturaBarra = altura * pontos[i].Valor / maximo;
            barras.Add(new BarraGrafico(
                pontos[i].Dia,
                pontos[i].Valor,
                X: i * passo + margem,
                Y: altura - alturaBarra,
                Largura: larguraBarra,
                Altura: alturaBarra));
        }

        return barras;
    }

    /// <summary>Número para atributo SVG, sempre com ponto decimal.</summary>
    public static string Formatar(double valor) =>
        valor.ToString("0.##", CultureInfo.InvariantCulture);
}
