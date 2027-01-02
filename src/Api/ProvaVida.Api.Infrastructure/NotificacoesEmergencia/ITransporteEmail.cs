namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte SMTP cru do canal de e-mail: uma mensagem já montada, sem
/// template nem regra de negócio. Existe como seam para os testes usarem um
/// fake e nunca enviarem e-mail real (RF-708.4); em produção a implementação
/// é <see cref="SmtpTransporteEmail"/>.
/// </summary>
public interface ITransporteEmail
{
    /// <summary>
    /// Envia uma mensagem. Lança exceção em falha de provedor/rede — quem
    /// traduz para resultado tipado é <see cref="GmailSmtpEmailEmergenciaService"/>.
    /// </summary>
    Task EnviarAsync(
        string destino,
        string assunto,
        string corpo,
        CancellationToken cancellationToken);
}
