namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Canal de WhatsApp das notificações de emergência (Fase 7, task 7.2).
/// Serve aos dois destinatários: o usuário (aviso da camada 2) e o contato
/// de emergência (acionamento e aviso de retorno) — o que muda é destino e
/// template, não o canal.
/// </summary>
/// <remarks>
/// Nenhum método lança exceção por falha de provedor, destino inválido ou
/// timeout: o desfecho vem em <see cref="ResultadoEnvioWhatsApp"/>. Exceção
/// só para cancelamento pedido pelo chamador. Sem credencial ou sem template
/// aprovado configurado, a implementação registrada devolve
/// <see cref="StatusEnvioWhatsApp.Desativado"/> sem tocar a rede (RF-708.2).
/// O destino é o telefone como cadastrado (DDD + número, com ou sem código
/// do país); a normalização para E.164 é da implementação do canal.
/// </remarks>
public interface IWhatsAppEmergenciaService
{
    /// <summary>
    /// Acionamento ao contato de emergência (RF-706), via template aprovado
    /// pela Meta com o texto literal aprovado.
    /// </summary>
    /// <param name="destino">WhatsApp do contato de emergência, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário sem check-in.</param>
    /// <param name="dataUltimoCheckin">
    /// Data (D) do último check-in conhecido pelo servidor. O texto aprovado
    /// do WhatsApp não cita a data (só o e-mail cita); o parâmetro existe
    /// para simetria com os outros canais e para o registro do episódio.
    /// </param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioWhatsApp> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso da camada 2 ao próprio usuário (RF-702.3): se não fizer check-in
    /// em 6 horas, o contato de emergência será avisado.
    /// </summary>
    /// <param name="destino">WhatsApp do próprio usuário, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioWhatsApp> EnviarAvisoUsuarioAsync(
        string destino,
        string nomeUsuario,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso de retorno ao contato (RF-705): o usuário voltou a fazer check-in.
    /// </summary>
    /// <param name="destino">WhatsApp do contato de emergência, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário que voltou.</param>
    /// <param name="dataRetorno">Data do check-in de retorno.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioWhatsApp> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Teste de envio disparado pelo Admin (Fase 8, task 8.5, RF-805):
    /// template de teste aprovado pela Meta com o texto fixo de
    /// <see cref="TemplatesTesteEnvio.TextoWhatsApp"/>. Sem o template de
    /// teste configurado, devolve desativado nomeando a variável que falta
    /// — sem afetar os envios de emergência.
    /// </summary>
    Task<ResultadoEnvioWhatsApp> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default);
}
