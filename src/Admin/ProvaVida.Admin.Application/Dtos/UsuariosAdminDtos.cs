namespace ProvaVida.Admin.Application.Dtos;

/// <summary>
/// Filtro da lista de usuários (RF-802). Normalização pura: página a partir
/// de 1, tamanho padrão 50 com teto 200 (protege a VM de 951 MB), busca
/// aparada e vazia virando <c>null</c>.
/// </summary>
public sealed class FiltroUsuariosAdmin
{
    public const int TamanhoPaginaPadrao = 50;
    public const int TamanhoPaginaMaximo = 200;

    public string? Busca { get; init; }
    public bool SomenteAtrasados { get; init; }
    public int Pagina { get; init; } = 1;
    public int TamanhoPagina { get; init; } = TamanhoPaginaPadrao;

    public FiltroUsuariosAdmin Normalizar() => new()
    {
        Busca = string.IsNullOrWhiteSpace(Busca) ? null : Busca.Trim(),
        SomenteAtrasados = SomenteAtrasados,
        Pagina = Math.Max(1, Pagina),
        TamanhoPagina = Math.Clamp(TamanhoPagina, 1, TamanhoPaginaMaximo),
    };

    /// <summary>Deslocamento SQL da página normalizada.</summary>
    public int Deslocamento => (Normalizar().Pagina - 1) * Normalizar().TamanhoPagina;
}

/// <summary>
/// Linha da lista de usuários (RF-802.1): e-mail <b>mascarado</b>
/// (decisão 4 fechada — integral só no detalhe).
/// </summary>
public sealed class UsuarioAdminDto
{
    public Guid Id { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string EmailMascarado { get; init; } = string.Empty;
    public DateTimeOffset CriadoEm { get; init; }

    /// <summary>Data local do último check-in conhecido pelo servidor.</summary>
    public DateOnly? UltimoCheckin { get; init; }

    public DateTimeOffset? UltimoHeartbeat { get; init; }

    /// <summary>Estado do episódio mais recente, se houver.</summary>
    public string? EstadoEpisodio { get; init; }

    /// <summary>
    /// Check-in atrasado pelo critério da Fase 7: sem check-in ontem nem
    /// hoje (dia America/Sao_Paulo), ou nunca fez check-in e a conta tem
    /// 48h ou mais.
    /// </summary>
    public bool CheckinAtrasado { get; init; }
}

/// <summary>Página da lista de usuários com o total do filtro.</summary>
public sealed class UsuariosPaginaDto
{
    public IReadOnlyList<UsuarioAdminDto> Itens { get; init; } = [];
    public int Total { get; init; }
    public int Pagina { get; init; }
    public int TamanhoPagina { get; init; }

    public int TotalPaginas =>
        TamanhoPagina <= 0 ? 0 : (int)Math.Ceiling(Total / (double)TamanhoPagina);
}

/// <summary>
/// Detalhe do usuário (RF-802.4): contato de emergência <b>integral</b>
/// (decisão 4 fechada — ferramenta de emergência). Sem localização.
/// </summary>
public sealed class UsuarioDetalheAdminDto
{
    public Guid Id { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Whatsapp { get; init; } = string.Empty;
    public string ContatoEmergenciaNome { get; init; } = string.Empty;
    public string ContatoEmergenciaEmail { get; init; } = string.Empty;
    public string ContatoEmergenciaWhatsapp { get; init; } = string.Empty;
    public DateTimeOffset CriadoEm { get; init; }
    public DateOnly? UltimoCheckin { get; init; }
    public DateTimeOffset? UltimoHeartbeat { get; init; }
    public string? EstadoEpisodio { get; init; }
    public bool CheckinAtrasado { get; init; }
}
