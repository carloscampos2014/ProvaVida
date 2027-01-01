using System.Globalization;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Normalização de telefone brasileiro para E.164 (<c>+55</c> + DDD + número),
/// formato exigido pelo Twilio (design da Fase 7). O cadastro guarda o
/// WhatsApp com DDD, sem código do país (10–11 dígitos); número já com
/// <c>+</c> passa direto. Vale para contato e usuário, e será reaproveitada
/// pelos canais de SMS (7.3) e ligação (7.4).
/// </summary>
public static class TelefoneE164
{
    /// <summary>
    /// Tenta normalizar <paramref name="telefone"/> para E.164.
    /// Aceita máscara/pontuação (<c>(11) 98765-4321</c>), prefixo
    /// internacional <c>00</c> e código do país com ou sem <c>+</c>.
    /// Devolve <c>false</c> para qualquer coisa que não seja um número
    /// brasileiro plausível — destino inválido falha sem tocar a rede
    /// (RF-707: o sistema não adivinha nem corrige dado do contato).
    /// </summary>
    public static bool TryNormalizar(string? telefone, out string e164)
    {
        e164 = string.Empty;
        if (string.IsNullOrWhiteSpace(telefone))
            return false;

        var texto = telefone.Trim();
        var temMais = texto.StartsWith('+');
        var digitos = new string(texto.Where(char.IsAsciiDigit).ToArray());

        // Prefixo internacional discado (0055...) equivale ao +.
        if (!temMais && digitos.StartsWith("00", StringComparison.Ordinal))
        {
            temMais = true;
            digitos = digitos[2..];
        }

        string nacional;
        if (temMais)
        {
            // Já internacional: só aceitamos Brasil (+55), que é o cadastro.
            if (!digitos.StartsWith("55", StringComparison.Ordinal))
                return false;
            nacional = digitos[2..];
        }
        else if (digitos.Length is 12 or 13
                 && digitos.StartsWith("55", StringComparison.Ordinal))
        {
            // Código do país sem o + (5511987654321).
            nacional = digitos[2..];
        }
        else
        {
            nacional = digitos;
        }

        if (!NacionalValido(nacional))
            return false;

        e164 = "+55" + nacional;
        return true;
    }

    private static bool NacionalValido(string nacional)
    {
        // DDD (2) + número: 8 dígitos (fixo) ou 9 começando com 9 (celular).
        if (nacional.Length is not (10 or 11))
            return false;

        var ddd = int.Parse(nacional[..2], CultureInfo.InvariantCulture);
        if (ddd < 11)
            return false;

        return nacional.Length == 10 || nacional[2] == '9';
    }
}
