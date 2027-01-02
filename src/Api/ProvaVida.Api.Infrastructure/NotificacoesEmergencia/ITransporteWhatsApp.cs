namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte WhatsApp cru do canal: template ou texto livre já escolhido,
/// destino já
/// normalizado em E.164 e variáveis posicionais já mapeadas — sem regra de
/// negócio. Existe como seam para os testes usarem um fake e nunca enviarem
/// mensagem real nem gastarem crédito (RF-708.4); em produção a
/// implementação é <see cref="TwilioTransporteWhatsApp"/>.
/// </summary>
public interface ITransporteWhatsApp
{
    /// <summary>
    /// Envia o template <paramref name="templateId"/> (Content SID do Twilio)
    /// para <paramref name="destinoE164"/> com as variáveis posicionais
    /// <paramref name="variaveis"/> ({{1}}, {{2}}... na ordem da lista).
    /// Devolve o id da mensagem no provedor. Lança exceção em falha de
    /// provedor/rede — quem traduz para resultado tipado é
    /// <see cref="TwilioWhatsAppEmergenciaService"/>.
    /// </summary>
    Task<string> EnviarTemplateAsync(
        string destinoE164,
        string templateId,
        IReadOnlyList<string> variaveis,
        CancellationToken cancellationToken);

    /// <summary>
    /// Envia texto livre (<c>Body</c>) para <paramref name="destinoE164"/> —
    /// o caminho que a backup-original sempre usou, sem template aprovado.
    /// Fora da janela de 24h a Meta pode recusar; a recusa volta como
    /// exceção de provedor e vira falha tipada do canal, como qualquer outra.
    /// </summary>
    Task<string> EnviarTextoAsync(
        string destinoE164,
        string texto,
        CancellationToken cancellationToken);
}
