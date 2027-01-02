using System.Net;
using System.Net.Mail;
using System.Text;

namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Transporte SMTP de produção (Gmail com App Password), usando o
/// <see cref="SmtpClient"/> da BCL — sem dependência nova na VM de 951 MB.
/// STARTTLS via <see cref="SmtpClient.EnableSsl"/> (porta 587); SSL implícito
/// da porta 465 não é suportado por este cliente.
/// </summary>
public sealed class SmtpTransporteEmail : ITransporteEmail
{
    private readonly EmailEmergenciaOptions _options;

    /// <summary>Inicializa o transporte com a configuração SMTP.</summary>
    public SmtpTransporteEmail(EmailEmergenciaOptions options)
    {
        _options = options;
    }

    /// <inheritdoc />
    public async Task EnviarAsync(
        string destino,
        string assunto,
        string corpo,
        CancellationToken cancellationToken)
    {
        using var mensagem = new MailMessage
        {
            From = new MailAddress(_options.Usuario, "ProvaVida", Encoding.UTF8),
            Subject = assunto,
            SubjectEncoding = Encoding.UTF8,
            Body = corpo,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        mensagem.To.Add(new MailAddress(destino));

        using var cliente = new SmtpClient(_options.Host, _options.Porta)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(_options.Usuario, _options.Senha),
            Timeout = _options.TimeoutSegundos * 1000
        };

        await cliente.SendMailAsync(mensagem, cancellationToken);
    }
}
