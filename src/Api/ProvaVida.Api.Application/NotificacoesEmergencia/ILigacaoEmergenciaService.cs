namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Canal de ligação de voz das notificações de emergência (Fase 7,
/// task 7.4). É só fallback: liga para o telefone (WhatsApp) do contato
/// quando e-mail + WhatsApp + SMS falharam os três (decisão 6 do Carlos,
/// RF-703.2). Não há ligação de retorno nem para o próprio usuário.
/// </summary>
/// <remarks>
/// A fronteira com a 7.5: <b>quando</b> ligar (os três canais falharam) e o
/// agendamento da 2ª tentativa espaçada (até 2 tentativas por acionamento,
/// RF-703.2) são do worker de episódios. Aqui mora a chamada em si: discar,
/// ler a mensagem aprovada duas vezes por TTS, esperar o desfecho e
/// devolvê-lo tipado em <see cref="ResultadoLigacaoEmergencia"/>.
/// Nenhum método lança exceção por falha de provedor, destino inválido ou
/// timeout; exceção só para cancelamento pedido pelo chamador. Sem
/// credencial ou sem remetente configurado, a implementação registrada
/// devolve <see cref="StatusLigacaoEmergencia.Desativado"/> sem tocar a
/// rede (RF-708.2). O destino é o telefone como cadastrado (DDD + número,
/// com ou sem código do país); a normalização para E.164 é da
/// implementação do canal.
/// </remarks>
public interface ILigacaoEmergenciaService
{
    /// <summary>
    /// Liga para o contato de emergência e lê a mensagem de acionamento
    /// aprovada (RF-706) duas vezes, sem menu interativo.
    /// </summary>
    /// <param name="destino">Telefone do contato de emergência, como cadastrado.</param>
    /// <param name="nomeUsuario">Nome do usuário sem check-in.</param>
    /// <param name="dataUltimoCheckin">
    /// Data (D) do último check-in conhecido pelo servidor. O texto de voz
    /// aprovado não cita a data (só o e-mail cita); o parâmetro existe para
    /// simetria com os outros canais e para o registro do episódio.
    /// </param>
    /// <param name="cancellationToken">Cancelamento do chamador.</param>
    Task<ResultadoLigacaoEmergencia> LigarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ligação de teste disparada pelo Admin (Fase 8, task 8.5, RF-805):
    /// texto fixo de teste lido uma vez
    /// (<see cref="TemplatesTesteEnvio.TextoLigacao"/>), mesmo desfecho
    /// tipado do acionamento.
    /// </summary>
    Task<ResultadoLigacaoEmergencia> LigarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default);
}
