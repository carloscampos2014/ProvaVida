namespace ProvaVida.Api.Infrastructure.NotificacoesEmergencia;

/// <summary>
/// Configuração do canal de e-mail (Gmail SMTP), lida das variáveis de
/// ambiente <c>EMAIL_HOST</c>, <c>EMAIL_PORT</c>, <c>EMAIL_USUARIO</c> e
/// <c>EMAIL_SENHA</c> (App Password) — padrão da Arquitetura §10 e do
/// restante da API (<c>DB_CONNECTION_STRING</c>, <c>JWT_SECRET</c>).
/// Credencial nunca vive no repositório nem em log (RF-708.1).
/// <c>EMAIL_HOST</c>/<c>EMAIL_PORT</c> são opcionais com o padrão Gmail que
/// a backup-original tinha no appsettings (smtp.gmail.com:587), e os nomes
/// antigos <c>Email__*</c> são aceitos: só usuário e senha — que o Carlos
/// já tem nas secrets — ativam o canal.
/// </summary>
/// <param name="Host">Servidor SMTP (ex.: smtp.gmail.com).</param>
/// <param name="Porta">Porta SMTP com STARTTLS (ex.: 587).</param>
/// <param name="Usuario">Usuário SMTP; também é o remetente.</param>
/// <param name="Senha">App Password do Gmail.</param>
/// <param name="TimeoutSegundos">Timeout próprio do envio (design: 30s).</param>
public sealed record EmailEmergenciaOptions(
    string Host,
    int Porta,
    string Usuario,
    string Senha,
    int TimeoutSegundos = 30)
{
    /// <summary>Nomes das variáveis de ambiente exigidas para ativar o canal.</summary>
    public static readonly string[] VariaveisObrigatorias =
        ["EMAIL_USUARIO", "EMAIL_SENHA"];

    /// <summary>Host SMTP padrão (Gmail), como no appsettings antigo.</summary>
    public const string HostPadrao = "smtp.gmail.com";

    /// <summary>Porta SMTP padrão (STARTTLS), como no appsettings antigo.</summary>
    public const int PortaPadrao = 587;

    /// <summary>
    /// Monta as opções a partir de um leitor de variáveis (ambiente em
    /// produção, dicionário em teste). Devolve <c>null</c> — canal desativado,
    /// RF-708.2 — se qualquer variável obrigatória faltar ou a porta for
    /// inválida; <paramref name="faltantes"/> lista só os nomes, nunca valores.
    /// </summary>
    public static EmailEmergenciaOptions? TryCreate(
        Func<string, string?> lerVariavel,
        out IReadOnlyList<string> faltantes)
    {
        var valores = new Dictionary<string, string?>();
        var faltando = new List<string>();

        string? Ler(string nome, string nomeAntigo)
        {
            var valor = lerVariavel(nome);
            return string.IsNullOrWhiteSpace(valor)
                ? lerVariavel(nomeAntigo)
                : valor;
        }

        foreach (var nome in VariaveisObrigatorias)
        {
            var valor = Ler(nome,
                nome == "EMAIL_USUARIO" ? "Email__Usuario" : "Email__Senha");
            valores[nome] = valor;
            if (string.IsNullOrWhiteSpace(valor))
                faltando.Add(nome);
        }

        var host = Ler("EMAIL_HOST", "Email__Host");
        var portaTexto = Ler("EMAIL_PORT", "Email__Port");
        var porta = PortaPadrao;
        if (!string.IsNullOrWhiteSpace(portaTexto)
            && !(int.TryParse(portaTexto, out porta)
                 && porta is > 0 and <= 65535))
            faltando.Add("EMAIL_PORT (valor inválido)");

        faltantes = faltando;
        if (faltando.Count > 0)
            return null;

        return new EmailEmergenciaOptions(
            string.IsNullOrWhiteSpace(host) ? HostPadrao : host.Trim(),
            porta,
            valores["EMAIL_USUARIO"]!.Trim(),
            valores["EMAIL_SENHA"]!);
    }

    /// <summary>Lê as opções do ambiente do processo; <c>null</c> = canal desativado.</summary>
    public static EmailEmergenciaOptions? FromEnvironment(out IReadOnlyList<string> faltantes) =>
        TryCreate(Environment.GetEnvironmentVariable, out faltantes);
}
