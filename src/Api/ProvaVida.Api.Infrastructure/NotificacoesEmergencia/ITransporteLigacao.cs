namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Estado de uma ligação no provedor, como ele reporta: status cru
/// (<c>queued</c>, <c>ringing</c>, <c>in-progress</c>, <c>completed</c>,
/// <c>busy</c>, <c>no-answer</c>, <c>failed</c>, <c>canceled</c>), quem
/// atendeu segundo a detecção de secretária eletrônica
/// (<c>human</c>, <c>machine_*</c>, <c>fax</c>, <c>unknown</c> ou nulo) e a
/// duração em segundos, quando houver.
/// </summary>
/// <param name="Status">Status cru da ligação no provedor.</param>
/// <param name="AtendidoPor">Resultado da detecção de secretária, quando houver.</param>
/// <param name="DuracaoSegundos">Duração da ligação, quando o provedor informa.</param>
public sealed record EstadoLigacaoProvedor(
    string Status,
    string? AtendidoPor,
    int? DuracaoSegundos);

/// <summary>
/// Transporte de ligação cru do canal: destino já normalizado em E.164 e
/// TwiML já montado — sem regra de negócio. Existe como seam para os
/// testes usarem um fake e nunca ligarem de verdade nem gastarem crédito
/// (RF-708.4); em produção a implementação é
/// <see cref="TwilioTransporteLigacao"/>.
/// </summary>
public interface ITransporteLigacao
{
    /// <summary>
    /// Disca para <paramref name="destinoE164"/> executando o
    /// <paramref name="twiml"/> ao atender. Devolve o id da ligação no
    /// provedor. Lança exceção em falha de provedor/rede — quem traduz
    /// para resultado tipado é <see cref="TwilioLigacaoEmergenciaService"/>.
    /// </summary>
    Task<string> IniciarLigacaoAsync(
        string destinoE164,
        string twiml,
        CancellationToken cancellationToken);

    /// <summary>
    /// Consulta o estado atual da ligação <paramref name="provedorId"/> no
    /// provedor. Lança exceção em falha de provedor/rede.
    /// </summary>
    Task<EstadoLigacaoProvedor> ConsultarEstadoAsync(
        string provedorId,
        CancellationToken cancellationToken);
}
