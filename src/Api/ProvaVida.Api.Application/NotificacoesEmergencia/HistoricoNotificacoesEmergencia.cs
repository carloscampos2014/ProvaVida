namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Filtros da consulta do histórico de notificações de emergência
/// (Fase 7, task 7.6): por usuário, por período, por episódio (D) e por
/// estado atual do episódio — base do dashboard da Fase 8. Todos os
/// filtros são opcionais e combináveis; sem filtro, devolve os
/// registros mais recentes de todos os usuários (uso interno/Admin —
/// quem expõe isso numa tela é a Fase 8, com a autorização dela).
/// </summary>
public sealed record FiltroHistoricoNotificacoesEmergencia
{
    /// <summary>Limite padrão de linhas por consulta.</summary>
    public const int LimitePadrao = 200;

    /// <summary>Teto de linhas por consulta (protege a VM de 951 MB).</summary>
    public const int LimiteMaximo = 500;

    /// <summary>Só registros deste usuário, quando informado.</summary>
    public Guid? UsuarioId { get; init; }

    /// <summary>
    /// Início do período sobre <c>criado_em</c> (inclusivo), quando
    /// informado.
    /// </summary>
    public DateTimeOffset? De { get; init; }

    /// <summary>
    /// Fim do período sobre <c>criado_em</c> (<b>exclusivo</b>: um dia
    /// inteiro é <c>De = dia 00:00, Ate = dia seguinte 00:00</c>),
    /// quando informado.
    /// </summary>
    public DateTimeOffset? Ate { get; init; }

    /// <summary>Só o episódio deste D (data do último check-in).</summary>
    public DateOnly? DataUltimoCheckin { get; init; }

    /// <summary>
    /// Só episódios cujo estado atual é este (um dos
    /// <see cref="EstadosEpisodioEmergencia"/>); devolve a linha de
    /// estado e as tentativas desses episódios.
    /// </summary>
    public string? Estado { get; init; }

    /// <summary>Máximo de linhas (1–500; fora disso é ajustado).</summary>
    public int Limite { get; init; } = LimitePadrao;

    /// <summary>Linhas a pular (paginação); negativo vira zero.</summary>
    public int Deslocamento { get; init; }

    /// <summary>
    /// Valida o filtro e devolve a cópia normalizada (limite e
    /// deslocamento ajustados, estado em minúsculas). Estado
    /// desconhecido ou período invertido é erro de quem chama —
    /// lançar aqui evita consulta silenciosamente vazia.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Estado fora dos conhecidos ou <see cref="De"/> maior/igual a
    /// <see cref="Ate"/>.
    /// </exception>
    public FiltroHistoricoNotificacoesEmergencia Normalizado()
    {
        string? estado = null;
        if (!string.IsNullOrWhiteSpace(Estado))
        {
            estado = Estado.Trim().ToLowerInvariant();
            if (estado is not (
                EstadosEpisodioEmergencia.HeartbeatAtivo
                or EstadosEpisodioEmergencia.AguardandoResposta
                or EstadosEpisodioEmergencia.Cancelado
                or EstadosEpisodioEmergencia.Disparado))
            {
                throw new ArgumentException(
                    $"Estado de episódio desconhecido: '{Estado}'.",
                    nameof(Estado));
            }
        }

        if (De.HasValue && Ate.HasValue && De.Value >= Ate.Value)
        {
            throw new ArgumentException(
                "Período invertido: De deve ser anterior a Ate.",
                nameof(De));
        }

        return this with
        {
            Estado = estado,
            Limite = Math.Clamp(Limite, 1, LimiteMaximo),
            Deslocamento = Math.Max(Deslocamento, 0),
        };
    }
}

/// <summary>
/// Uma linha do histórico: a linha de estado do episódio
/// (<c>tipo='episodio'</c>, canal <c>'nenhum'</c>) ou uma tentativa de
/// envio (aviso ao usuário, acionamento, retorno), como gravada pela
/// 7.5 (RF-704.4). Responde quem foi detectado/suspenso/avisado/
/// acionado, quando, por qual canal e com que resultado — só com o
/// banco, sem depender de log. Sem corpo de mensagem (RF-704.5) e com
/// o destino mascarado: o destino integral fica só no banco.
/// </summary>
public sealed class RegistroHistoricoNotificacaoEmergencia
{
    /// <summary>Identificador do usuário do episódio.</summary>
    public Guid UsuarioId { get; init; }

    /// <summary>Nome do usuário (quem foi detectado).</summary>
    public string UsuarioNome { get; init; } = string.Empty;

    /// <summary>D do episódio (data do último check-in conhecido).</summary>
    public DateOnly DataUltimoCheckin { get; init; }

    /// <summary>Tipo da linha (um dos <see cref="TiposNotificacaoEmergencia"/>).</summary>
    public string Tipo { get; init; } = string.Empty;

    /// <summary>Canal (um dos <see cref="CanaisNotificacaoEmergencia"/>).</summary>
    public string Canal { get; init; } = string.Empty;

    /// <summary>Número da tentativa naquele tipo/canal do episódio.</summary>
    public int Tentativa { get; init; }

    /// <summary>
    /// Destino mascarado (<c>j***@exemplo.com</c>,
    /// <c>(11) *****-8888</c>); <c>null</c> na linha de estado.
    /// </summary>
    public string? DestinoMascarado { get; init; }

    /// <summary>
    /// Estado do episódio (linha de estado) ou desfecho da tentativa
    /// (<c>tentando</c>/<c>enviado</c>/<c>falhou</c>/<c>desativado</c>).
    /// </summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>Fim da janela de graça (linha de estado, camada 2).</summary>
    public DateTimeOffset? JanelaExpiraEm { get; init; }

    /// <summary>Retry de ligação agendado (linha de estado).</summary>
    public DateTimeOffset? ProximaTentativaEm { get; init; }

    /// <summary>Id da mensagem/ligação no provedor, quando houver.</summary>
    public string? ProvedorId { get; init; }

    /// <summary>Motivo da falha, sem segredo, quando houver.</summary>
    public string? Erro { get; init; }

    /// <summary>Quando a linha nasceu (detecção ou início da tentativa).</summary>
    public DateTimeOffset CriadoEm { get; init; }

    /// <summary>Última transição de estado ou desfecho da tentativa.</summary>
    public DateTimeOffset AtualizadoEm { get; init; }
}

/// <summary>
/// Leitura do histórico de notificações de emergência (Fase 7,
/// task 7.6) sobre <c>notificacoes_emergencia</c> (V006). Só consulta:
/// quem grava é o worker da 7.5. Sem tela nem endpoint nesta task —
/// é a base que o dashboard da Fase 8 vai consumir.
/// </summary>
public interface IHistoricoNotificacoesEmergenciaRepository
{
    /// <summary>
    /// Registros do histórico conforme o filtro, do mais recente para
    /// o mais antigo (<c>criado_em</c> desc; desempate determinístico
    /// por episódio, tipo, canal e tentativa — tentativas em paralelo
    /// nascem no mesmo instante).
    /// </summary>
    Task<IReadOnlyList<RegistroHistoricoNotificacaoEmergencia>> ListarAsync(
        FiltroHistoricoNotificacoesEmergencia filtro,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Máscara de destino para o histórico (mesmo espírito das máscaras de
/// log dos canais 7.1–7.4): e-mail vira primeira letra + domínio,
/// telefone vira DDD + últimos 4 dígitos. Entrada irreconhecível vira
/// <c>***</c> — nunca devolve o destino integral.
/// </summary>
public static class MascaradorDestinoEmergencia
{
    /// <summary>Mascara e-mail ou telefone; <c>null</c>/vazio passa.</summary>
    public static string? Mascarar(string? destino)
    {
        if (string.IsNullOrWhiteSpace(destino))
            return null;

        var arroba = destino.IndexOf('@');
        if (arroba > 0)
            return $"{destino[0]}***{destino[arroba..]}";

        var digitos = new string(destino.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length switch
        {
            // Com código do país: +55 (11) *****-8888
            13 when digitos.StartsWith("55", StringComparison.Ordinal) =>
                $"+55 ({digitos[2..4]}) *****-{digitos[^4..]}",
            // Como cadastrado (DDD + número): (11) *****-8888
            10 or 11 => $"({digitos[..2]}) *****-{digitos[^4..]}",
            _ => "***",
        };
    }
}
