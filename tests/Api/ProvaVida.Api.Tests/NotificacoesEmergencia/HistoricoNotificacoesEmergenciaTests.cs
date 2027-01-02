using FluentAssertions;
using ProvaVida.Api.Application.NotificacoesEmergencia;

namespace ProvaVida.Api.Tests.NotificacoesEmergencia;

/// <summary>
/// Testes unitários da task 7.6: máscara de destino do histórico e
/// normalização/validação do filtro. A consulta em si é provada nos
/// testes de integração do repositório (PostgreSQL real).
/// </summary>
public class HistoricoNotificacoesEmergenciaTests
{
    [Theory]
    [InlineData("joao.teste@example.com", "j***@example.com")]
    [InlineData("maria@teste.com", "m***@teste.com")]
    [InlineData("11988888888", "(11) *****-8888")]
    [InlineData("1133334444", "(11) *****-4444")]
    [InlineData("+5511988888888", "+55 (11) *****-8888")]
    [InlineData("sem-arroba-nem-numero", "***")]
    [InlineData("123", "***")]
    public void Mascarar_NuncaDevolveDestinoIntegral(string destino, string esperado)
    {
        MascaradorDestinoEmergencia.Mascarar(destino).Should().Be(esperado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Mascarar_VazioViraNull(string? destino)
    {
        MascaradorDestinoEmergencia.Mascarar(destino).Should().BeNull();
    }

    [Fact]
    public void Filtro_Padrao_Limite200SemDeslocamento()
    {
        var filtro = new FiltroHistoricoNotificacoesEmergencia().Normalizado();

        filtro.Limite.Should().Be(200);
        filtro.Deslocamento.Should().Be(0);
        filtro.Estado.Should().BeNull();
    }

    [Fact]
    public void Filtro_LimiteEDeslocamentoForaDaFaixa_SaoAjustados()
    {
        var filtro = new FiltroHistoricoNotificacoesEmergencia
        {
            Limite = 10_000,
            Deslocamento = -5,
        }.Normalizado();

        filtro.Limite.Should().Be(
            FiltroHistoricoNotificacoesEmergencia.LimiteMaximo);
        filtro.Deslocamento.Should().Be(0);

        new FiltroHistoricoNotificacoesEmergencia { Limite = 0 }
            .Normalizado().Limite.Should().Be(1);
    }

    [Theory]
    [InlineData("disparado")]
    [InlineData(" DISPARADO ")]
    [InlineData("heartbeat_ativo")]
    [InlineData("aguardando_resposta")]
    [InlineData("cancelado")]
    public void Filtro_EstadoConhecido_NormalizaMinusculas(string estado)
    {
        var filtro = new FiltroHistoricoNotificacoesEmergencia
        {
            Estado = estado,
        }.Normalizado();

        filtro.Estado.Should().Be(estado.Trim().ToLowerInvariant());
    }

    [Fact]
    public void Filtro_EstadoDesconhecido_Lanca()
    {
        var acao = () => new FiltroHistoricoNotificacoesEmergencia
        {
            Estado = "enviado", // status de tentativa, não estado de episódio
        }.Normalizado();

        acao.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Filtro_PeriodoInvertido_Lanca()
    {
        var acao = () => new FiltroHistoricoNotificacoesEmergencia
        {
            De = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero),
            Ate = new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero),
        }.Normalizado();

        acao.Should().Throw<ArgumentException>();
    }
}
