namespace ProvaVida.Admin.Application.Dtos;

/// <summary>Estados do episódio (espelho da Fase 7, sem acoplar à API).</summary>
public static class EstadosEpisodioAdmin
{
    public const string HeartbeatAtivo = "heartbeat_ativo";
    public const string AguardandoResposta = "aguardando_resposta";
    public const string Cancelado = "cancelado";
    public const string Disparado = "disparado";

    public static readonly IReadOnlyList<string> Todos =
        [HeartbeatAtivo, AguardandoResposta, Cancelado, Disparado];
}

/// <summary>
/// Filtro do histórico de notificações (RF-803), espelhando a 7.6:
/// usuário, período sobre <c>criado_em</c> (fim exclusivo), episódio D e
/// estado atual — combináveis. Paginação 200/500 como na 7.6.
/// </summary>
public sealed class FiltroNotificacoesAdmin
{
    public const int TamanhoPaginaPadrao = 200;
    public const int TamanhoPaginaMaximo = 500;

    public Guid? UsuarioId { get; init; }
    public DateTimeOffset? De { get; init; }
    public DateTimeOffset? Ate { get; init; }
    public DateOnly? DataUltimoCheckin { get; init; }
    public string? Estado { get; init; }
    public int Pagina { get; init; } = 1;
    public int TamanhoPagina { get; init; } = TamanhoPaginaPadrao;

    /// <summary>
    /// Normaliza e valida: estado desconhecido ou período invertido é
    /// erro de quem chama (como na 7.6), não consulta vazia silenciosa.
    /// </summary>
    public FiltroNotificacoesAdmin Normalizar()
    {
        string? estado = null;
        if (!string.IsNullOrWhiteSpace(Estado))
        {
            estado = Estado.Trim().ToLowerInvariant();
            if (!EstadosEpisodioAdmin.Todos.Contains(estado))
                throw new ArgumentException(
                    $"Estado de episódio desconhecido: '{Estado}'.", nameof(Estado));
        }

        if (De.HasValue && Ate.HasValue && De.Value >= Ate.Value)
            throw new ArgumentException(
                "Período invertido: De deve ser anterior a Ate.", nameof(De));

        return new FiltroNotificacoesAdmin
        {
            UsuarioId = UsuarioId,
            De = De,
            Ate = Ate,
            DataUltimoCheckin = DataUltimoCheckin,
            Estado = estado,
            Pagina = Math.Max(1, Pagina),
            TamanhoPagina = Math.Clamp(TamanhoPagina, 1, TamanhoPaginaMaximo),
        };
    }

    public int Deslocamento => (Normalizar().Pagina - 1) * Normalizar().TamanhoPagina;
}

/// <summary>
/// Linha do histórico (RF-803.1): estado do episódio
/// (<c>tipo='episodio'</c>) ou tentativa de envio. Destino sempre
/// mascarado (RF-803.3), sem corpo de mensagem (RF-803.4), erro sem
/// segredo como gravado pela 7.5.
/// </summary>
public sealed class NotificacaoAdminDto
{
    public Guid UsuarioId { get; init; }
    public string UsuarioNome { get; init; } = string.Empty;
    public DateOnly DataUltimoCheckin { get; init; }
    public string Tipo { get; init; } = string.Empty;
    public string Canal { get; init; } = string.Empty;
    public int Tentativa { get; init; }
    public string? DestinoMascarado { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset? JanelaExpiraEm { get; init; }
    public DateTimeOffset? ProximaTentativaEm { get; init; }
    public string? ProvedorId { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    public DateTimeOffset AtualizadoEm { get; init; }

    /// <summary>Linha de estado do episódio (vs tentativa de envio).</summary>
    public bool EhEpisodio => Tipo == "episodio";
}

/// <summary>Página do histórico com o total do filtro.</summary>
public sealed class NotificacoesPaginaDto
{
    public IReadOnlyList<NotificacaoAdminDto> Itens { get; init; } = [];
    public int Total { get; init; }
    public int Pagina { get; init; }
    public int TamanhoPagina { get; init; }

    public int TotalPaginas =>
        TamanhoPagina <= 0 ? 0 : (int)Math.Ceiling(Total / (double)TamanhoPagina);
}
