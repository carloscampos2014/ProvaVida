namespace ProvaVida.Admin.Application.Dtos;

/// <summary>
/// Filtro do histórico de check-ins de um usuário (RF-804): período
/// sobre a data local do aparelho (<c>checkins.data</c>), os dois
/// extremos inclusivos, combinável com paginação. Um check-in por dia,
/// então página padrão de 50 cobre quase dois meses; teto 200 protege
/// a VM de 951 MB.
/// </summary>
public sealed class FiltroCheckinsAdmin
{
    public const int TamanhoPaginaPadrao = 50;
    public const int TamanhoPaginaMaximo = 200;

    public Guid UsuarioId { get; init; }
    public DateOnly? De { get; init; }
    public DateOnly? Ate { get; init; }
    public int Pagina { get; init; } = 1;
    public int TamanhoPagina { get; init; } = TamanhoPaginaPadrao;

    /// <summary>
    /// Normaliza e valida: período invertido é erro de quem chama
    /// (como nas 7.6/8.3), não consulta vazia silenciosa.
    /// </summary>
    public FiltroCheckinsAdmin Normalizar()
    {
        if (De.HasValue && Ate.HasValue && De.Value > Ate.Value)
            throw new ArgumentException(
                "Período invertido: De deve ser anterior ou igual a Ate.",
                nameof(De));

        return new FiltroCheckinsAdmin
        {
            UsuarioId = UsuarioId,
            De = De,
            Ate = Ate,
            Pagina = Math.Max(1, Pagina),
            TamanhoPagina = Math.Clamp(TamanhoPagina, 1, TamanhoPaginaMaximo),
        };
    }

    public int Deslocamento => (Normalizar().Pagina - 1) * Normalizar().TamanhoPagina;
}

/// <summary>
/// Linha do histórico (RF-804.1): data local do aparelho e quando o
/// check-in chegou ao servidor. <b>Sem localização</b> (RF-804.3,
/// decisão 4 fechada): latitude/longitude existem na tabela e não
/// saem da consulta nem existem neste DTO.
/// </summary>
public sealed class CheckinAdminDto
{
    public DateOnly Data { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>
/// Histórico de check-ins de um usuário (RF-804): cabeçalho com último
/// check-in, último sinal do aparelho (RF-804.2) e leitura de atraso
/// pelo critério da Fase 7, mais a página de check-ins mais recentes
/// primeiro. Usuário inexistente devolve <c>null</c> na query; usuário
/// sem check-in devolve cabeçalho com página vazia.
/// </summary>
public sealed class CheckinsUsuarioAdminDto
{
    public Guid UsuarioId { get; init; }
    public string UsuarioNome { get; init; } = string.Empty;

    /// <summary>Data local do último check-in conhecido pelo servidor.</summary>
    public DateOnly? UltimoCheckin { get; init; }

    /// <summary>Último heartbeat recebido ("último sinal do aparelho").</summary>
    public DateTimeOffset? UltimoHeartbeat { get; init; }

    /// <summary>Dia America/Sao_Paulo no momento da consulta.</summary>
    public DateOnly Hoje { get; init; }

    /// <summary>
    /// Atrasado pelo critério da Fase 7: sem check-in ontem nem hoje,
    /// ou nunca fez check-in e a conta tem 48h ou mais.
    /// </summary>
    public bool CheckinAtrasado { get; init; }

    /// <summary>Dias entre hoje (SP) e o último check-in; nulo se nunca.</summary>
    public int? DiasDesdeUltimoCheckin =>
        UltimoCheckin is null ? null : Hoje.DayNumber - UltimoCheckin.Value.DayNumber;

    public IReadOnlyList<CheckinAdminDto> Itens { get; init; } = [];
    public int Total { get; init; }
    public int Pagina { get; init; }
    public int TamanhoPagina { get; init; }

    public int TotalPaginas =>
        TamanhoPagina <= 0 ? 0 : (int)Math.Ceiling(Total / (double)TamanhoPagina);
}
