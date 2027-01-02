using System.Globalization;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Textos de SMS da Fase 7 num lugar só (RF-706, aprovados por Carlos em
/// 2026-12-31, literais — os mesmos do WhatsApp). SMS não passa por template
/// aprovado: o texto vai direto no corpo da mensagem. Template + parâmetros
/// reconstroem o texto; o corpo integral não é gravado no histórico
/// (RF-704.5).
/// </summary>
/// <remarks>
/// Segmentos (declarado na task 7.3): os acentos do português (ã, ç, ê...)
/// tiram a mensagem do alfabeto GSM-7 e forçam UCS-2, onde cada segmento
/// leva 70 caracteres (67 nas mensagens concatenadas). O acionamento tem
/// ~200 caracteres com um nome curto — <b>3 segmentos</b>; o retorno tem
/// ~90 — <b>2 segmentos</b>. O Twilio cobra por segmento, então o custo do
/// SMS é o de 3 (acionamento) / 2 (retorno) mensagens, ainda na casa de
/// dezenas de centavos por acionamento (RF-708.3). Encurtar o texto para
/// caber em menos segmentos mudaria o texto aprovado — não feito.
/// </remarks>
public static class TemplatesSmsEmergencia
{
    /// <summary>Texto do acionamento ao contato (aprovado, RF-706).</summary>
    public static string TextoAcionamentoContato(string nomeUsuario) =>
        $"ProvaVida: {nomeUsuario} não faz check-in há mais de 48 horas e não " +
        "respondeu aos lembretes do aplicativo. Você é o contato de emergência " +
        $"dele(a). Por favor, tente falar com {nomeUsuario} ou verificar se está tudo bem.";

    /// <summary>Texto do aviso de retorno ao contato (aprovado, RF-706).</summary>
    public static string TextoRetornoContato(string nomeUsuario, DateOnly dataRetorno)
    {
        var data = dataRetorno.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return $"ProvaVida: {nomeUsuario} voltou a fazer check-in hoje ({data}). " +
               "Obrigado por estar por perto.";
    }
}
