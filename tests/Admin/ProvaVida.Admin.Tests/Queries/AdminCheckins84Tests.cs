using FluentAssertions;
using ProvaVida.Admin.Application.Dtos;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>Unitários do filtro e da ausência de localização da 8.4 (RF-804).</summary>
public class AdminCheckins84Tests
{
    [Fact]
    public void Filtro_NormalizaLimites()
    {
        var f = new FiltroCheckinsAdmin
        {
            UsuarioId = Guid.NewGuid(), Pagina = 0, TamanhoPagina = 9999,
        }.Normalizar();
        f.Pagina.Should().Be(1);
        f.TamanhoPagina.Should().Be(FiltroCheckinsAdmin.TamanhoPaginaMaximo);
        new FiltroCheckinsAdmin().Normalizar().TamanhoPagina
            .Should().Be(FiltroCheckinsAdmin.TamanhoPaginaPadrao);
    }

    [Fact]
    public void Filtro_PeriodoInvertidoLanca_MesmoDiaNao()
    {
        var dia = new DateOnly(2027, 1, 10);
        FluentActions.Invoking(() => new FiltroCheckinsAdmin
            { De = dia, Ate = dia.AddDays(-1) }.Normalizar())
            .Should().Throw<ArgumentException>();
        new FiltroCheckinsAdmin { De = dia, Ate = dia }.Normalizar()
            .De.Should().Be(dia);
    }

    [Fact]
    public void Dtos_NaoExpoemLocalizacao()
    {
        // RF-804.3: nenhuma propriedade de coordenada/localização pode
        // existir nos DTOs que chegam à tela, mesmo a tabela guardando.
        string[] proibidos =
            ["latitude", "longitude", "coordenada", "localizacao", "mapa"];
        foreach (var tipo in new[]
                 {
                     typeof(CheckinAdminDto),
                     typeof(CheckinsUsuarioAdminDto),
                     typeof(FiltroCheckinsAdmin),
                 })
        {
            tipo.GetProperties().Select(p => p.Name.ToLowerInvariant())
                .Should().NotContain(nome =>
                    proibidos.Any(p => nome.Contains(p)),
                    $"{tipo.Name} não pode expor localização");
        }
    }

    [Fact]
    public void DiasDesdeUltimoCheckin_CalculaENuloSemCheckin()
    {
        new CheckinsUsuarioAdminDto
        {
            Hoje = new DateOnly(2027, 1, 10),
            UltimoCheckin = new DateOnly(2027, 1, 7),
        }.DiasDesdeUltimoCheckin.Should().Be(3);
        new CheckinsUsuarioAdminDto { Hoje = new DateOnly(2027, 1, 10) }
            .DiasDesdeUltimoCheckin.Should().BeNull();
    }
}
