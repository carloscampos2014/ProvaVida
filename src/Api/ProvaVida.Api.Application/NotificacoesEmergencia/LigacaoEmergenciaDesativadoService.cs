using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Implementação do canal de ligação quando não há credencial Twilio ou
/// remetente de voz configurado (RF-708.2): devolve
/// <see cref="StatusLigacaoEmergencia.Desativado"/> sem tocar a rede, para
/// a API subir e funcionar normalmente enquanto a conta não existe. Canal
/// desativado conta como falha para a repetição do episódio (RF-704.2),
/// mas fica distinguível no histórico.
/// </summary>
public sealed class LigacaoEmergenciaDesativadoService : ILigacaoEmergenciaService
{
    private readonly ILogger<LigacaoEmergenciaDesativadoService> _logger;
    private readonly IReadOnlyList<string>? _faltantes;

    /// <summary>Inicializa o serviço desativado.</summary>
    public LigacaoEmergenciaDesativadoService(
        ILogger<LigacaoEmergenciaDesativadoService> logger,
        IReadOnlyList<string>? faltantes = null)
    {
        _logger = logger;
        _faltantes = faltantes;
    }

    /// <inheritdoc />
    public Task<ResultadoLigacaoEmergencia> LigarAcionamentoContatoAsync(
        string destino,
        string nomeUsuario,
        DateOnly dataUltimoCheckin,
        CancellationToken cancellationToken = default)
    {
        _logger.LogWarning(
            "Ligação de emergência não feita: canal desativado, " +
            "credencial/remetente TWILIO_* não configurado.");
        return Task.FromResult(ResultadoLigacaoEmergencia.Desativado(_faltantes));
    }

    /// <inheritdoc />
    public Task<ResultadoLigacaoEmergencia> LigarTesteAsync(
        string destino,
        CancellationToken cancellationToken = default) =>
        LigarAcionamentoContatoAsync(
            destino, string.Empty, default, cancellationToken);
}
