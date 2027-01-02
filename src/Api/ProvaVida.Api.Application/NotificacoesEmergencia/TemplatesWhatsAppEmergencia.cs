using System.Globalization;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Textos de WhatsApp da Fase 7 num lugar só (RF-706, aprovados por Carlos em
/// 2026-12-31, literais) e o mapeamento das variáveis posicionais dos
/// templates aprovados pela Meta. O texto registrado na Meta tem que ser
/// idêntico a estes, com <c>{{1}}</c>, <c>{{2}}</c>... nos lugares dos
/// parâmetros; o nome/ID (Content SID do Twilio) de cada template entra por
/// configuração quando a aprovação existir — nunca neste arquivo, porque
/// ainda não existe. Template + parâmetros reconstroem o texto; o corpo
/// integral não é gravado no histórico (RF-704.5).
/// </summary>
public static class TemplatesWhatsAppEmergencia
{
    /// <summary>
    /// Texto do acionamento ao contato (aprovado, RF-706). Na Meta:
    /// "ProvaVida: {{1}} não faz check-in há mais de 48 horas e não respondeu
    /// aos lembretes do aplicativo. Você é o contato de emergência dele(a).
    /// Por favor, tente falar com {{2}} ou verificar se está tudo bem."
    /// </summary>
    public static string TextoAcionamentoContato(string nomeUsuario) =>
        $"ProvaVida: {nomeUsuario} não faz check-in há mais de 48 horas e não " +
        "respondeu aos lembretes do aplicativo. Você é o contato de emergência " +
        $"dele(a). Por favor, tente falar com {nomeUsuario} ou verificar se está tudo bem.";

    /// <summary>
    /// Variáveis posicionais do template de acionamento: {{1}} e {{2}} são o
    /// nome do usuário (o texto aprovado cita o nome duas vezes; a data de D
    /// não entra neste texto — só no e-mail).
    /// </summary>
    public static IReadOnlyList<string> VariaveisAcionamentoContato(string nomeUsuario) =>
        [nomeUsuario, nomeUsuario];

    /// <summary>
    /// Texto do aviso da camada 2 ao próprio usuário (aprovado, RF-706).
    /// Sem parâmetros: o template na Meta é este texto fechado.
    /// </summary>
    public const string TextoAvisoUsuario =
        "ProvaVida: não recebemos seu check-in há mais de 48 horas. " +
        "Se você está bem, abra o aplicativo e faça seu check-in. " +
        "Se não fizer em 6 horas, avisaremos seu contato de emergência.";

    /// <summary>Variáveis do template do aviso ao usuário: nenhuma.</summary>
    public static IReadOnlyList<string> VariaveisAvisoUsuario() => [];

    /// <summary>
    /// Texto do aviso de retorno ao contato (aprovado, RF-706). Na Meta:
    /// "ProvaVida: {{1}} voltou a fazer check-in hoje ({{2}}). Obrigado por
    /// estar por perto."
    /// </summary>
    public static string TextoRetornoContato(string nomeUsuario, DateOnly dataRetorno)
    {
        var data = dataRetorno.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return $"ProvaVida: {nomeUsuario} voltou a fazer check-in hoje ({data}). " +
               "Obrigado por estar por perto.";
    }

    /// <summary>
    /// Variáveis posicionais do template de retorno: {{1}} nome do usuário,
    /// {{2}} data do check-in de retorno (dd/MM/yyyy).
    /// </summary>
    public static IReadOnlyList<string> VariaveisRetornoContato(
        string nomeUsuario, DateOnly dataRetorno) =>
        [nomeUsuario, dataRetorno.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)];
}
