namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Canal de SMS das notificações de emergência (Fase 7, task 7.3). Só fala
/// com o contato de emergência — acionamento e aviso de retorno; o aviso da
/// camada 2 ao próprio usuário é e-mail + WhatsApp, sem SMS (RF-702.3).
/// </summary>
/// <remarks>
/// Nenhum método lança exceção por falha de provedor, destino inválido ou
/// timeout: o desfecho vem em <see cref="ResultadoEnvioSms"/>. Exceção só
/// para cancelamento pedido pelo chamador. Sem credencial ou sem remetente
/// configurado, a implementação registrada devolve
/// <see cref="StatusEnvioSms.Desativado"/> sem tocar a rede (RF-708.2).
/// O destino é o telefone como cadastrado (DDD + número, com ou sem código
/// do país); a normalização para E.164 é da implementação do canal. SMS não
/// exige template aprovado: o texto aprovado (RF-706) vai no corpo.
/// </remarks>
public interface ISmsEmergenciaService
{
    /// <summary>Acionamento ao contato de emergência (RF-706).</summary>
    /// <param name="destino">Telefone do contato de emergência, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário sem check-in.</param>
    /// <param name="dataUltimoCheckin">
    /// Data (D) do último check-in conhecido pelo servidor. O texto aprovado
    /// do SMS não cita a data (só o e-mail cita); o parâmetro existe para
    /// simetria com os outros canais e para o registro do episódio.
    /// </param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioSms> EnviarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aviso de retorno ao contato (RF-705): o usuário voltou a fazer check-in.
    /// </summary>
    /// <param name="destino">Telefone do contato de emergência, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário que voltou.</param>
    /// <param name="dataRetorno">Data do check-in de retorno.</param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoEnvioSms> EnviarRetornoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Teste de envio disparado pelo Admin (Fase 8, task 8.5, RF-805):
    /// texto fixo de teste (<see cref="TemplatesTesteEnvio.TextoSms"/>).
    /// </summary>
    Task<ResultadoEnvioSms> EnviarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default);
}
