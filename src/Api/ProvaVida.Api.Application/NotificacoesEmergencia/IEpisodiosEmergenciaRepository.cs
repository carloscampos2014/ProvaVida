namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Persistência dos episódios de emergência (Fase 7, task 7.5) sobre
/// <c>notificacoes_emergencia</c> (V006). A unicidade por episódio é a
/// trava de idempotência (RF-704.3), não a memória do processo.
/// </summary>
public interface IEpisodiosEmergenciaRepository
{
    /// <summary>
    /// Candidatos da detecção diária: D até <paramref name="dataLimite"/>
    /// (anteontem) com check-in, ou conta criada há 48h+ sem nenhum
    /// check-in. Episódio já <c>disparado</c> com canal entregue fica
    /// fora (RF-704.1); sem entrega volta para repetição (RF-704.2);
    /// <c>aguardando_resposta</c> e <c>cancelado</c> não são avaliados
    /// aqui. Conta excluída não aparece (cascade, RF-701.5).
    /// </summary>
    Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarCandidatosDeteccaoAsync(
        DateOnly dataLimite,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);

    /// <summary>Episódios <c>aguardando_resposta</c> com janela expirada.</summary>
    Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarJanelasExpiradasAsync(
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Episódios <c>disparado</c> sem canal entregue com a 2ª tentativa
    /// de ligação vencida (<c>proxima_tentativa_em</c>).
    /// </summary>
    Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarRetriesLigacaoAsync(
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Episódios acionados com canal entregue, usuário já de volta
    /// (check-in depois de D) e aviso de retorno ainda não entregue.
    /// </summary>
    Task<IReadOnlyList<CandidatoEpisodioEmergencia>> ListarRetornosPendentesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Retorno pendente de um usuário, se houver (gatilho do check-in).</summary>
    Task<CandidatoEpisodioEmergencia?> ObterRetornoPendenteAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Insere ou atualiza a linha de estado do episódio
    /// (<c>tipo='episodio'</c>), com janela/retry conforme a transição.
    /// </summary>
    Task SalvarEstadoAsync(
        Guid usuarioId,
        DateOnly dataUltimoCheckin,
        string estado,
        DateTimeOffset? janelaExpiraEm,
        DateTimeOffset? proximaTentativaEm,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra a tentativa com <c>status='tentando'</c> <b>antes</b> do
    /// envio. Devolve <c>false</c> se a unicidade conflitar — aquele
    /// canal/tentativa já foi tratado e não deve reenviar.
    /// </summary>
    Task<bool> TentarRegistrarTentativaAsync(
        TentativaEmergencia tentativa,
        CancellationToken cancellationToken = default);

    /// <summary>Atualiza a tentativa com o desfecho do canal.</summary>
    Task AtualizarTentativaAsync(
        Guid usuarioId,
        DateOnly dataUltimoCheckin,
        string tipo,
        string canal,
        int tentativa,
        string status,
        string? provedorId,
        string? erro,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Menor instante pendente no banco (janela de graça ou retry de
    /// ligação), para o worker calcular quando acordar.
    /// </summary>
    Task<DateTimeOffset?> ObterProximoEventoPendenteAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Data (SP) da última detecção executada, se houver.</summary>
    Task<DateOnly?> ObterUltimaDeteccaoAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Marca a detecção do dia como executada (recuperação).</summary>
    Task RegistrarDeteccaoAsync(
        DateOnly data,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default);
}
