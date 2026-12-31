using System.Security;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Texto de voz da Fase 7 num lugar só (RF-706, adaptação para voz do texto
/// aprovado por Carlos em 2026-12-31, declarada no spec). A ligação lê a
/// mensagem duas vezes por TTS, sem pedir dado nenhum e sem menu —
/// ligação pedindo tecla parece golpe. Template + parâmetros reconstroem o
/// texto; o corpo integral não é gravado no histórico (RF-704.5).
/// </summary>
public static class TemplatesLigacaoEmergencia
{
    /// <summary>Texto falado no acionamento ao contato (aprovado, RF-706).</summary>
    public static string TextoAcionamentoContato(string nomeUsuario) =>
        "Aqui é o ProvaVida, aplicativo de prova de vida. " +
        $"{nomeUsuario} não faz check-in há mais de 48 horas e você é o " +
        "contato de emergência dele(a). Por favor, tente falar com " +
        $"{nomeUsuario} ou verificar se está tudo bem.";

    /// <summary>
    /// TwiML inline da ligação: <c>Say</c> em pt-BR lendo o texto aprovado
    /// duas vezes (<c>loop="2"</c>), sem menu interativo e sem precisar
    /// hospedar XML em lugar nenhum. O nome do usuário é escapado como XML
    /// — nome com <c>&amp;</c>, <c>&lt;</c> etc. não quebra o documento nem
    /// injeta verbo TwiML.
    /// </summary>
    public static string TwimlAcionamentoContato(string nomeUsuario)
    {
        var texto = SecurityElement.Escape(TextoAcionamentoContato(nomeUsuario))
                    ?? string.Empty;
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
               "<Response>" +
               $"<Say voice=\"Polly.Camila\" language=\"pt-BR\" loop=\"2\">{texto}</Say>" +
               "</Response>";
    }
}
