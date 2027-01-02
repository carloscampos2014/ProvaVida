namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Pedido da permissão de notificação dos lembretes locais (RF-606).
/// A implementação concreta vive no projeto App, porque a explicação e o
/// pedido em runtime são UI/plataforma; esta interface mantém o fluxo de
/// login sem depender do MAUI.
/// </summary>
public interface IPermissaoLembretesService
{
    /// <summary>
    /// Pede a permissão de notificação se ainda for necessário: explica para
    /// que serve antes do pedido do sistema (Android 13+), e se for negada
    /// avisa uma única vez que os lembretes não vão aparecer, sem insistir
    /// nos próximos logins (RF-606.1, RF-606.2). Best-effort: falha aqui
    /// nunca bloqueia o login.
    /// </summary>
    Task SolicitarSeNecessarioAsync();
}
