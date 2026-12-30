namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Persistência do <see cref="EstadoLembretes"/>. A implementação concreta usa
/// Preferences do MAUI Essentials e vive no projeto App
/// (<c>MauiEstadoLembretesStore</c>), porque a Mobile.Application não referencia
/// o MAUI; esta interface mantém as regras testáveis sem aparelho.
/// </summary>
public interface IEstadoLembretesStore
{
    /// <summary>Lê o estado salvo; estado vazio se nunca foi gravado.</summary>
    EstadoLembretes Ler();

    /// <summary>Grava o estado, substituindo o anterior.</summary>
    void Salvar(EstadoLembretes estado);

    /// <summary>Apaga todo o estado (exclusão de conta, RF-605.2).</summary>
    void Limpar();
}
