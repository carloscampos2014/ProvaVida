namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Canal de e-mail das notificações de emergência (Fase 7, task 7.1).
/// Serve aos dois destinatários: o usuário (aviso da camada 2) e o contato
/// de emergência (acionamento e aviso de retorno) — o que muda é destino e
/// template, não o canal.
/// </summary>
/// <remarks>
/// Nenhum método lança exceção por falha de provedor, destino inválido ou
/// timeout: o desfecho vem em <see cref="ResultadoEnvioEmail"/>. Exceção só
/// para cancelamento pedido pelo chamador. Sem credencial configurada, a
/// implementação registrada devolve <see cref="StatusEnvioEmail.Desativado"/>
/// sem tocar a rede (RF-708.2).
/// </remarks>
public interface IEmailEmergenciaService
{
    /// <summary>
    /// Acionamento ao contato de emergência (RF-706): assunto aprovado e
    /// corpo longo explicando o ProvaVida e desde quando não chega check-in.
    /// </summary>
    /// <param name="destino">E-mail do contato de emergência.</param>
    /// <param name="nomeUsuario">Nome do usuário sem check-in.</param>
    /// <param name="dataUltimoCheckin">Data (D) do último check-in conhecido pelo servidor.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioEmail> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso da camada 2 ao próprio usuário (RF-702.3): se não fizer check-in
    /// em 6 horas, o contato de emergência será avisado.
    /// </summary>
    /// <param name="destino">E-mail do próprio usuário.</param>
    /// <param name="nomeUsuario">Nome do usuário.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioEmail> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso de retorno ao contato (RF-705): o usuário voltou a fazer check-in.
    /// </summary>
    /// <param name="destino">E-mail do contato de emergência.</param>
    /// <param name="nomeUsuario">Nome do usuário que voltou.</param>
    /// <param name="dataRetorno">Data do check-in de retorno.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioEmail> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Teste de envio disparado pelo Admin (Fase 8, task 8.5, RF-805):
    /// texto fixo de teste (<see cref="TemplatesTesteEnvio"/>), nunca o de
    /// emergência, para o destino que o admin digitou.
    /// </summary>
    Task<ResultadoEnvioEmail> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default);
}
