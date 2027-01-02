namespace ProvaVida.Admin.Application.Dtos;

/// <summary>Um arquivo de backup conhecido na pasta (RF-806.1).</summary>
public sealed class ArquivoBackupAdminDto
{
    public string Nome { get; init; } = string.Empty;
    public string Caminho { get; init; } = string.Empty;
    public long TamanhoBytes { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>
/// Estado do backup como a tela mostra (RF-806.1): pasta, retenção,
/// quantidade e último backup — ou a ausência declarada, sem fingir.
/// </summary>
public sealed class EstadoBackupAdminDto
{
    public string Pasta { get; init; } = string.Empty;
    public bool PastaExiste { get; init; }
    public int Retencao { get; init; }
    public int Quantidade { get; init; }
    public long TamanhoTotalBytes { get; init; }
    public ArquivoBackupAdminDto? Ultimo { get; init; }
    public IReadOnlyList<ArquivoBackupAdminDto> Recentes { get; init; } = [];

    /// <summary>
    /// Há episódio em janela de graça agora (design 8.6: declarar na tela,
    /// porque backup pesado no meio da janela é evitável). Null quando não
    /// deu para consultar.
    /// </summary>
    public bool? JanelaGracaAberta { get; init; }
}

/// <summary>
/// Resultado de um disparo manual (RF-806.2): sucesso/falhou/desativado,
/// sem segredo e sem saída bruta do processo.
/// </summary>
public sealed class ResultadoBackupAdminDto
{
    public string Status { get; init; } = string.Empty;
    public string? Arquivo { get; init; }
    public long? TamanhoBytes { get; init; }
    public long DuracaoMs { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>Disparo manual registrado (auditoria RF-807.4), só leitura.</summary>
public sealed class BackupRecenteAdminDto
{
    public string Status { get; init; } = string.Empty;
    public string? Arquivo { get; init; }
    public long? TamanhoBytes { get; init; }
    public long? DuracaoMs { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}
