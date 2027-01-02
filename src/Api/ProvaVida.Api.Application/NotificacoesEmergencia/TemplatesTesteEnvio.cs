using System.Security;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Textos fixos do teste de envio disparado pelo Admin (Fase 8, task 8.5,
/// RF-805.2). Identificam-se como teste em todos os canais — nunca o texto
/// de emergência aprovado (RF-706), para não assustar ninguém nem parecer
/// acionamento real. Montados no servidor: a tela do Admin escolhe canal e
/// destino, nunca o texto.
/// </summary>
public static class TemplatesTesteEnvio
{
    /// <summary>Assunto do e-mail de teste.</summary>
    public const string AssuntoEmail = "ProvaVida — mensagem de teste";

    /// <summary>Corpo do e-mail de teste.</summary>
    public const string CorpoEmail =
        "Olá! Esta é uma mensagem de teste do ProvaVida, disparada pelo " +
        "painel de administração para conferir se o canal de e-mail está " +
        "funcionando. Não é uma emergência e nenhuma ação é necessária.";

    /// <summary>
    /// Texto do WhatsApp de teste. Na Meta, o template aprovado tem que ser
    /// este texto fechado, sem variáveis — o Content SID entra pela variável
    /// <c>TWILIO_WHATSAPP_TEMPLATE_TESTE</c>.
    /// </summary>
    public const string TextoWhatsApp =
        "ProvaVida: esta é uma mensagem de teste do painel de " +
        "administração, para conferir se o canal de WhatsApp está " +
        "funcionando. Não é uma emergência.";

    /// <summary>Texto do SMS de teste.</summary>
    public const string TextoSms =
        "ProvaVida: mensagem de teste do painel de administração. " +
        "Não é uma emergência.";

    /// <summary>Texto falado na ligação de teste (lido uma vez, sem menu).</summary>
    public const string TextoLigacao =
        "Aqui é o ProvaVida. Esta é uma ligação de teste do painel de " +
        "administração, para conferir se o canal de voz está funcionando. " +
        "Não é uma emergência. Obrigado.";

    /// <summary>TwiML da ligação de teste: Say pt-BR uma vez, sem menu.</summary>
    public static string TwimlLigacao()
    {
        var texto = SecurityElement.Escape(TextoLigacao) ?? string.Empty;
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
               "<Response>" +
               $"<Say voice=\"Polly.Camila\" language=\"pt-BR\">{texto}</Say>" +
               "</Response>";
    }
}
