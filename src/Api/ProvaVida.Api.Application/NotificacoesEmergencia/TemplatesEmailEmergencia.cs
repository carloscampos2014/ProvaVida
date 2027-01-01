using System.Globalization;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Textos de e-mail da Fase 7 num lugar só (RF-706, aprovados por Carlos em
/// 2026-12-31). Template + parâmetros reconstroem o texto; o corpo integral
/// não é gravado no histórico (RF-704.5).
/// </summary>
public static class TemplatesEmailEmergencia
{
    /// <summary>Assunto do acionamento ao contato (texto aprovado, RF-706).</summary>
    public static string AssuntoAcionamentoContato(string nomeUsuario) =>
        $"ProvaVida — {nomeUsuario} está há mais de 48 horas sem fazer check-in";

    /// <summary>
    /// Corpo longo do acionamento ao contato: quem somos, o fato (desde
    /// quando não chega check-in ao servidor) e o pedido de verificação.
    /// </summary>
    public static string CorpoAcionamentoContato(string nomeUsuario, DateOnly dataUltimoCheckin)
    {
        var data = dataUltimoCheckin.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return
            "Olá,\n\n" +
            "Aqui é o ProvaVida, um aplicativo de prova de vida. " +
            $"{nomeUsuario} usa o aplicativo para confirmar todos os dias que está bem " +
            "e cadastrou você como contato de emergência.\n\n" +
            $"O último check-in de {nomeUsuario} que chegou até nós foi em {data}, " +
            "há mais de 48 horas, e os lembretes do aplicativo não foram respondidos.\n\n" +
            $"Por favor, tente falar com {nomeUsuario} ou verificar se está tudo bem. " +
            "Se vocês já se falaram e está tudo certo, pode desconsiderar este aviso: " +
            "pode ser apenas o celular sem internet.\n\n" +
            "Obrigado por estar por perto.\n" +
            "Equipe ProvaVida";
    }

    /// <summary>Assunto do aviso da camada 2 ao próprio usuário (RF-706).</summary>
    public const string AssuntoAvisoUsuario =
        "ProvaVida: não recebemos seu check-in há mais de 48 horas";

    /// <summary>Corpo do aviso da camada 2 ao próprio usuário (texto aprovado, RF-706).</summary>
    public static string CorpoAvisoUsuario(string nomeUsuario) =>
        $"Olá, {nomeUsuario}.\n\n" +
        "ProvaVida: não recebemos seu check-in há mais de 48 horas. " +
        "Se você está bem, abra o aplicativo e faça seu check-in. " +
        "Se não fizer em 6 horas, avisaremos seu contato de emergência.";

    /// <summary>Assunto do aviso de retorno ao contato.</summary>
    public static string AssuntoRetornoContato(string nomeUsuario) =>
        $"ProvaVida: {nomeUsuario} voltou a fazer check-in";

    /// <summary>Corpo do aviso de retorno ao contato (texto aprovado, RF-706).</summary>
    public static string CorpoRetornoContato(string nomeUsuario, DateOnly dataRetorno)
    {
        var data = dataRetorno.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return $"ProvaVida: {nomeUsuario} voltou a fazer check-in hoje ({data}). " +
               "Obrigado por estar por perto.";
    }
}
