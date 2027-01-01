namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte SMS cru do canal: destino já normalizado em E.164 e texto já
/// montado — sem regra de negócio. Existe como seam para os testes usarem
/// um fake e nunca enviarem mensagem real nem gastarem crédito (RF-708.4);
/// em produção a implementação é <see cref="TwilioTransporteSms"/>.
/// </summary>
public interface ITransporteSms
{
    /// <summary>
    /// Envia o SMS <paramref name="texto"/> para
    /// <paramref name="destinoE164"/>. Devolve o id da mensagem no
    /// provedor. Lança exceção em falha de provedor/rede — quem traduz para
    /// resultado tipado é <see cref="TwilioSmsEmergenciaService"/>.
    /// </summary>
    Task<string> EnviarTextoAsync(
        string destinoE164,
        string texto,
        CancellationToken cancellationToken);
}
