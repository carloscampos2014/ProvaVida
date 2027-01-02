namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Horários, textos e chaves de estado dos lembretes locais de check-in (Fase 6),
/// num lugar só. Horários e textos aprovados por Carlos em 2026-12-30.
/// </summary>
public static class LembretesCheckinConstantes
{
    /// <summary>Hora local do lembrete diário (lembrete 1).</summary>
    public const int HoraLembreteDiario = 20;

    /// <summary>Hora local do lembrete do segundo dia sem check-in (lembrete 2, em D+2).</summary>
    public const int HoraLembreteSegundoDia = 21;

    /// <summary>Título das notificações dos dois lembretes.</summary>
    public const string Titulo = "ProvaVida";

    /// <summary>Corpo do lembrete das 20h (dia sem check-in).</summary>
    public const string TextoLembreteDiario =
        "Você ainda não fez seu check-in de hoje. Toque para confirmar que está tudo bem.";

    /// <summary>Corpo do lembrete das 21h do segundo dia sem check-in (D+2).</summary>
    public const string TextoLembreteSegundoDia =
        "Faz 2 dias sem check-in. Faça o seu agora; se não fizer até amanhã, seu contato de emergência será avisado.";

    /// <summary>Chave do estado: id do usuário dono dos lembretes.</summary>
    public const string ChaveUsuarioId = "lembretes.usuario_id";

    /// <summary>Chave do estado: data do último check-in local (yyyy-MM-dd ou vazio).</summary>
    public const string ChaveUltimoCheckin = "lembretes.ultimo_checkin";

    /// <summary>Chave do estado: data do primeiro login neste aparelho (yyyy-MM-dd).</summary>
    public const string ChavePrimeiroLogin = "lembretes.primeiro_login";

    /// <summary>Chave do estado: aviso único de permissão de notificação já exibido (RF-606.2).</summary>
    public const string ChavePermissaoAvisada = "lembretes.permissao_avisada";
}
