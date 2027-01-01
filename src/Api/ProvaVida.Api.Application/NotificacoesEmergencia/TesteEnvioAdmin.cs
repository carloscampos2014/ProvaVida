using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>Canais que o Admin pode testar (RF-805.1), um por vez.</summary>
public static class CanaisTesteEnvio
{
    public const string Email = "email";
    public const string WhatsApp = "whatsapp";
    public const string Sms = "sms";
    public const string Ligacao = "ligacao";

    public static readonly IReadOnlyList<string> Todos =
        [Email, WhatsApp, Sms, Ligacao];

    /// <summary>Normaliza o canal recebido; <c>null</c> se desconhecido.</summary>
    public static string? Normalizar(string? canal)
    {
        var normalizado = canal?.Trim().ToLowerInvariant();
        return normalizado is not null && Todos.Contains(normalizado)
            ? normalizado
            : null;
    }
}

/// <summary>
/// Resultado tipado de um teste de envio (RF-805): o desfecho do canal como
/// veio, destino sempre mascarado, sem segredo e sem corpo da mensagem.
/// </summary>
public sealed record ResultadoTesteEnvio(
    string Canal,
    string Status,
    string DestinoMascarado,
    string? ProvedorId,
    string? Erro,
    DateTimeOffset CriadoEm);

/// <summary>
/// Registro do disparo manual (RF-805.4), fora da tabela de episódios para
/// não contaminar a máquina de estados da Fase 7. Só o destino mascarado é
/// gravado — o integral não persiste.
/// </summary>
public interface ITestesEnvioRepository
{
    Task RegistrarAsync(
        ResultadoTesteEnvio resultado,
        CancellationToken cancellationToken = default);
}

/// <summary>Dispara um teste de canal a pedido do Admin (RF-805).</summary>
public interface ITesteEnvioService
{
    /// <summary>
    /// Envia o texto de teste fixo pelo canal pedido, registra o disparo e
    /// devolve o resultado tipado. Canal desconhecido ou destino vazio é
    /// erro de quem chama (<see cref="ArgumentException"/>); falha de
    /// provedor/canal desativado é dado no resultado, não exceção.
    /// </summary>
    Task<ResultadoTesteEnvio> DispararAsync(
        string canal,
        string destino,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementação do teste de envio: reaproveita os canais da Fase 7 (nunca
/// um caminho paralelo, RF-805.1) com os textos fixos de
/// <see cref="TemplatesTesteEnvio"/>. Trava contra disparo repetido: mesmo
/// canal + destino em menos de 60 segundos devolve o resultado anterior sem
/// enviar de novo — clique duplo não gasta crédito duas vezes nem acorda
/// ninguém em dobro. A trava é em memória (processo único na VM); reiniciar
/// a API a zera, o que é aceitável para um disparo manual confirmado na tela.
/// </summary>
public sealed class TesteEnvioService : ITesteEnvioService
{
    /// <summary>Janela da trava contra disparo repetido.</summary>
    public static readonly TimeSpan JanelaTrava = TimeSpan.FromSeconds(60);

    private readonly IEmailEmergenciaService _email;
    private readonly IWhatsAppEmergenciaService _whatsApp;
    private readonly ISmsEmergenciaService _sms;
    private readonly ILigacaoEmergenciaService _ligacao;
    private readonly ITestesEnvioRepository _repository;
    private readonly TimeProvider _relogio;
    private readonly ILogger<TesteEnvioService> _logger;
    private readonly object _travaLock = new();
    private readonly Dictionary<string, ResultadoTesteEnvio> _ultimos = new();

    public TesteEnvioService(
        IEmailEmergenciaService email,
        IWhatsAppEmergenciaService whatsApp,
        ISmsEmergenciaService sms,
        ILigacaoEmergenciaService ligacao,
        ITestesEnvioRepository repository,
        TimeProvider relogio,
        ILogger<TesteEnvioService> logger)
    {
        _email = email;
        _whatsApp = whatsApp;
        _sms = sms;
        _ligacao = ligacao;
        _repository = repository;
        _relogio = relogio;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ResultadoTesteEnvio> DispararAsync(
        string canal,
        string destino,
        CancellationToken cancellationToken = default)
    {
        var canalNormalizado = CanaisTesteEnvio.Normalizar(canal)
            ?? throw new ArgumentException(
                $"Canal de teste desconhecido: '{canal}'.", nameof(canal));
        if (string.IsNullOrWhiteSpace(destino))
            throw new ArgumentException(
                "Destino do teste é obrigatório.", nameof(destino));
        var destinoLimpo = destino.Trim();

        var chaveTrava = $"{canalNormalizado}:{destinoLimpo.ToLowerInvariant()}";
        lock (_travaLock)
        {
            if (_ultimos.TryGetValue(chaveTrava, out var anterior)
                && _relogio.GetUtcNow() - anterior.CriadoEm < JanelaTrava)
            {
                _logger.LogWarning(
                    "Teste de envio ({Canal}) para {Destino} barrado pela " +
                    "trava de repetição de {Segundos}s.",
                    canalNormalizado, anterior.DestinoMascarado,
                    (int)JanelaTrava.TotalSeconds);
                return anterior;
            }
        }

        var (status, provedorId, erro) = canalNormalizado switch
        {
            CanaisTesteEnvio.Email => Mapear(
                await _email.EnviarTesteAsync(destinoLimpo, cancellationToken)),
            CanaisTesteEnvio.WhatsApp => Mapear(
                await _whatsApp.EnviarTesteAsync(destinoLimpo, cancellationToken)),
            CanaisTesteEnvio.Sms => Mapear(
                await _sms.EnviarTesteAsync(destinoLimpo, cancellationToken)),
            _ => Mapear(
                await _ligacao.LigarTesteAsync(destinoLimpo, cancellationToken)),
        };

        var resultado = new ResultadoTesteEnvio(
            canalNormalizado,
            status,
            MascararDestino(destinoLimpo),
            provedorId,
            erro,
            _relogio.GetUtcNow());

        await _repository.RegistrarAsync(resultado, cancellationToken);

        lock (_travaLock)
            _ultimos[chaveTrava] = resultado;

        _logger.LogInformation(
            "Teste de envio ({Canal}) para {Destino}: {Status}.",
            canalNormalizado, resultado.DestinoMascarado, status);
        return resultado;
    }

    private static (string Status, string? ProvedorId, string? Erro) Mapear(
        ResultadoEnvioEmail r) =>
        (r.Status.ToString().ToLowerInvariant(), r.ProvedorId, r.Erro);

    private static (string Status, string? ProvedorId, string? Erro) Mapear(
        ResultadoEnvioWhatsApp r) =>
        (r.Status.ToString().ToLowerInvariant(), r.ProvedorId, r.Erro);

    private static (string Status, string? ProvedorId, string? Erro) Mapear(
        ResultadoEnvioSms r) =>
        (r.Status.ToString().ToLowerInvariant(), r.ProvedorId, r.Erro);

    private static (string Status, string? ProvedorId, string? Erro) Mapear(
        ResultadoLigacaoEmergencia r) =>
        (r.Status switch
        {
            StatusLigacaoEmergencia.Atendida => "enviado",
            StatusLigacaoEmergencia.NaoAtendida => "nao_atendida",
            StatusLigacaoEmergencia.Desativado => "desativado",
            _ => "falhou",
        }, r.ProvedorId, r.Erro);

    /// <summary>
    /// Máscara do destino registrado/exibido, espelhando a regra da 7.6/8.3:
    /// e-mail <c>j***@teste.com</c>, telefone com DDD + últimos 4 dígitos,
    /// irreconhecível vira <c>***</c>.
    /// </summary>
    internal static string MascararDestino(string destino)
    {
        var arroba = destino.IndexOf('@');
        if (arroba > 0)
            return $"{destino[0]}***{destino[arroba..]}";

        var digitos = new string(destino.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length switch
        {
            13 when digitos.StartsWith("55", StringComparison.Ordinal) =>
                $"+55 ({digitos[2..4]}) *****-{digitos[^4..]}",
            10 or 11 => $"({digitos[..2]}) *****-{digitos[^4..]}",
            _ => "***",
        };
    }
}
