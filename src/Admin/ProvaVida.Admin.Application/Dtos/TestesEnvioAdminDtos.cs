namespace ProvaVida.Admin.Application.Dtos;

/// <summary>Canais testáveis pelo Admin (RF-805.1), um por vez.</summary>
public static class CanaisTesteEnvioAdmin
{
    public const string Email = "email";
    public const string WhatsApp = "whatsapp";
    public const string Sms = "sms";
    public const string Ligacao = "ligacao";

    public static readonly IReadOnlyList<string> Todos =
        [Email, WhatsApp, Sms, Ligacao];

    /// <summary>Rótulo exibido na tela para cada canal.</summary>
    public static string Rotulo(string canal) => canal switch
    {
        Email => "E-mail",
        WhatsApp => "WhatsApp",
        Sms => "SMS",
        Ligacao => "Ligação",
        _ => canal,
    };
}

/// <summary>
/// Resultado de um teste de envio como a API devolve (RF-805): desfecho
/// tipado do canal, destino mascarado, sem segredo e sem corpo.
/// </summary>
public sealed class ResultadoTesteEnvioAdminDto
{
    public string Canal { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string DestinoMascarado { get; init; } = "***";
    public string? ProvedorId { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>Teste de envio recente registrado (RF-805.4), só leitura.</summary>
public sealed class TesteEnvioRecenteAdminDto
{
    public string Canal { get; init; } = string.Empty;
    public string DestinoMascarado { get; init; } = "***";
    public string Status { get; init; } = string.Empty;
    public string? ProvedorId { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}
