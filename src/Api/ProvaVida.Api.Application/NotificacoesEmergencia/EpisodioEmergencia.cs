namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Estados do episódio de emergência (nomes reaproveitados do
/// <c>backup-original</c>, Fase 7 task 7.5). Gravados na linha de estado
/// (<c>tipo='episodio'</c>) de <c>notificacoes_emergencia</c> (V006).
/// </summary>
public static class EstadosEpisodioEmergencia
{
    /// <summary>Camada 1: heartbeat recente suspendeu; reavalia todo dia.</summary>
    public const string HeartbeatAtivo = "heartbeat_ativo";

    /// <summary>Camada 2: usuário avisado, janela de graça de 6h aberta.</summary>
    public const string AguardandoResposta = "aguardando_resposta";

    /// <summary>Check-in dentro da janela; contato não é acionado.</summary>
    public const string Cancelado = "cancelado";

    /// <summary>Contato de emergência acionado (RF-703).</summary>
    public const string Disparado = "disparado";
}

/// <summary>Tipos de linha em <c>notificacoes_emergencia</c> (V006).</summary>
public static class TiposNotificacaoEmergencia
{
    /// <summary>Linha de estado do episódio (uma por episódio).</summary>
    public const string Episodio = "episodio";

    /// <summary>Tentativa de aviso da camada 2 ao próprio usuário.</summary>
    public const string AvisoUsuario = "aviso_usuario";

    /// <summary>Tentativa de acionamento do contato de emergência.</summary>
    public const string Acionamento = "acionamento";

    /// <summary>Tentativa de aviso de retorno ao contato (RF-705).</summary>
    public const string Retorno = "retorno";
}

/// <summary>Canais gravados em <c>notificacoes_emergencia.canal</c>.</summary>
public static class CanaisNotificacaoEmergencia
{
    /// <summary>Linha de estado, sem canal.</summary>
    public const string Nenhum = "nenhum";

    /// <summary>E-mail (Gmail SMTP).</summary>
    public const string Email = "email";

    /// <summary>WhatsApp (Twilio).</summary>
    public const string WhatsApp = "whatsapp";

    /// <summary>SMS (Twilio).</summary>
    public const string Sms = "sms";

    /// <summary>Ligação de voz (Twilio, só fallback).</summary>
    public const string Ligacao = "ligacao";
}

/// <summary>Status de uma linha de tentativa de envio.</summary>
public static class StatusTentativaEmergencia
{
    /// <summary>
    /// Inserida antes do envio (trava de idempotência). Processo morto no
    /// meio deixa este status, tratado como falha no ciclo seguinte —
    /// nunca duplicar vale mais que nunca atrasar (design da Fase 7).
    /// </summary>
    public const string Tentando = "tentando";

    /// <summary>Provedor aceitou (ligação: pessoa atendeu).</summary>
    public const string Enviado = "enviado";

    /// <summary>Falha do provedor, destino inválido, timeout ou não atendeu.</summary>
    public const string Falhou = "falhou";

    /// <summary>Canal desativado por falta de credencial (RF-708.2).</summary>
    public const string Desativado = "desativado";
}

/// <summary>
/// Um usuário e o estado do seu episódio, como as consultas do worker
/// devolvem (detecção, janela expirada, retry de ligação, retorno
/// pendente). <see cref="DataUltimoCheckin"/> é o D do episódio;
/// <see cref="DataUltimoCheckinAtual"/> é o maior check-in conhecido agora
/// (maior que D = usuário voltou). Classe com construtor sem parâmetros
/// para o Dapper materializar (DATE/TIMESTAMPTZ não casam com o
/// construtor posicional de um record).
/// </summary>
public sealed class CandidatoEpisodioEmergencia
{
    /// <summary>Identificador do usuário.</summary>
    public Guid UsuarioId { get; init; }

    /// <summary>Nome do usuário.</summary>
    public string Nome { get; init; } = string.Empty;

    /// <summary>E-mail do usuário (aviso da camada 2).</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>WhatsApp do usuário (aviso da camada 2).</summary>
    public string Whatsapp { get; init; } = string.Empty;

    /// <summary>Nome do contato de emergência.</summary>
    public string ContatoEmergenciaNome { get; init; } = string.Empty;

    /// <summary>E-mail do contato de emergência.</summary>
    public string ContatoEmergenciaEmail { get; init; } = string.Empty;

    /// <summary>WhatsApp do contato de emergência.</summary>
    public string ContatoEmergenciaWhatsapp { get; init; } = string.Empty;

    /// <summary>D: data do último check-in conhecido (ou criação da conta).</summary>
    public DateOnly DataUltimoCheckin { get; init; }

    /// <summary>Maior check-in conhecido agora; maior que D = voltou.</summary>
    public DateOnly? DataUltimoCheckinAtual { get; init; }

    /// <summary>Criação da conta (regra das 48h sem nenhum check-in).</summary>
    public DateTimeOffset CriadoEm { get; init; }

    /// <summary>Último heartbeat recebido, se houver.</summary>
    public DateTimeOffset? UltimoHeartbeatEm { get; init; }

    /// <summary>Estado do episódio, se já existe linha de estado.</summary>
    public string? Estado { get; init; }

    /// <summary>Fim da janela de graça, quando aguardando resposta.</summary>
    public DateTimeOffset? JanelaExpiraEm { get; init; }

    /// <summary>Retry de ligação agendado, quando houver.</summary>
    public DateTimeOffset? ProximaTentativaEm { get; init; }

    /// <summary>Algum canal do acionamento confirmou envio.</summary>
    public bool TemCanalEntregue { get; init; }

    /// <summary>Canais entregues separados por vírgula (string_agg).</summary>
    public string? CanaisEntreguesCsv { get; init; }

    /// <summary>Maior tentativa já registrada nos canais do acionamento.</summary>
    public int MaiorTentativaAcionamento { get; init; }

    /// <summary>Maior tentativa de ligação já registrada.</summary>
    public int MaiorTentativaLigacao { get; init; }

    /// <summary>Maior tentativa de retorno já registrada.</summary>
    public int MaiorTentativaRetorno { get; init; }

    /// <summary>Instante da última tentativa de acionamento.</summary>
    public DateTimeOffset? UltimaTentativaAcionamentoEm { get; init; }

    /// <summary>Instante da última tentativa de retorno.</summary>
    public DateTimeOffset? UltimaTentativaRetornoEm { get; init; }

    /// <summary>Canais do acionamento que confirmaram envio.</summary>
    public IReadOnlyList<string> CanaisEntregues =>
        string.IsNullOrWhiteSpace(CanaisEntreguesCsv)
            ? Array.Empty<string>()
            : CanaisEntreguesCsv.Split(
                ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Usuário fez check-in depois do D deste episódio.</summary>
    public bool UsuarioVoltou =>
        DataUltimoCheckinAtual.HasValue
        && DataUltimoCheckinAtual.Value > DataUltimoCheckin;
}

/// <summary>
/// Linha de tentativa a registrar <b>antes</b> do envio: a unicidade no
/// banco é a trava que impede duplicidade (RF-704.3).
/// </summary>
public sealed record TentativaEmergencia(
    Guid UsuarioId,
    DateOnly DataUltimoCheckin,
    string Tipo,
    string Canal,
    int Tentativa,
    string Destino,
    DateTimeOffset Agora);
