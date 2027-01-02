using System.Globalization;
using ProvaVida.Mobile.Application.Lembretes;

namespace ProvaVida.Mobile.App.Services;

/// <summary>
/// Implementação de <see cref="IEstadoLembretesStore"/> sobre Preferences do
/// MAUI Essentials, com as chaves do design da Fase 6. Datas em yyyy-MM-dd;
/// valor ausente ou ilegível é tratado como não gravado.
/// </summary>
public class MauiEstadoLembretesStore : IEstadoLembretesStore
{
    private const string FormatoData = "yyyy-MM-dd";

    /// <inheritdoc/>
    public EstadoLembretes Ler()
    {
        return new EstadoLembretes
        {
            UsuarioId = LerGuid(LembretesCheckinConstantes.ChaveUsuarioId),
            UltimoCheckin = LerData(LembretesCheckinConstantes.ChaveUltimoCheckin),
            PrimeiroLogin = LerData(LembretesCheckinConstantes.ChavePrimeiroLogin),
            PermissaoAvisada = Preferences.Default.Get(
                LembretesCheckinConstantes.ChavePermissaoAvisada, false)
        };
    }

    /// <inheritdoc/>
    public void Salvar(EstadoLembretes estado)
    {
        GravarGuid(LembretesCheckinConstantes.ChaveUsuarioId, estado.UsuarioId);
        GravarData(LembretesCheckinConstantes.ChaveUltimoCheckin, estado.UltimoCheckin);
        GravarData(LembretesCheckinConstantes.ChavePrimeiroLogin, estado.PrimeiroLogin);
        Preferences.Default.Set(
            LembretesCheckinConstantes.ChavePermissaoAvisada, estado.PermissaoAvisada);
    }

    /// <inheritdoc/>
    public void Limpar()
    {
        Preferences.Default.Remove(LembretesCheckinConstantes.ChaveUsuarioId);
        Preferences.Default.Remove(LembretesCheckinConstantes.ChaveUltimoCheckin);
        Preferences.Default.Remove(LembretesCheckinConstantes.ChavePrimeiroLogin);
        Preferences.Default.Remove(LembretesCheckinConstantes.ChavePermissaoAvisada);
    }

    private static Guid? LerGuid(string chave)
    {
        var texto = Preferences.Default.Get(chave, string.Empty);
        return Guid.TryParse(texto, out var valor) ? valor : null;
    }

    private static DateOnly? LerData(string chave)
    {
        var texto = Preferences.Default.Get(chave, string.Empty);
        return DateOnly.TryParseExact(
            texto, FormatoData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var valor)
            ? valor
            : null;
    }

    private static void GravarGuid(string chave, Guid? valor)
    {
        if (valor.HasValue)
            Preferences.Default.Set(chave, valor.Value.ToString());
        else
            Preferences.Default.Remove(chave);
    }

    private static void GravarData(string chave, DateOnly? valor)
    {
        if (valor.HasValue)
            Preferences.Default.Set(chave, valor.Value.ToString(FormatoData, CultureInfo.InvariantCulture));
        else
            Preferences.Default.Remove(chave);
    }
}
