namespace ProvaVida.Admin.Application.Dtos;

/// <summary>
/// Máscara de dado pessoal nas listas do Admin (decisão 4 fechada),
/// espelhando a regra da 7.6 (<c>MascaradorDestinoEmergencia</c>):
/// e-mail <c>j***@teste.com</c>, telefone <c>(11) *****-8888</c> ou
/// <c>+55 (11) *****-8888</c>, irreconhecível vira <c>***</c>.
/// Integral só no detalhe do usuário.
/// </summary>
public static class MascaraAdmin
{
    public static string Mascarar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return "***";

        var arroba = valor.IndexOf('@');
        if (arroba > 0)
            return $"{valor[0]}***{valor[arroba..]}";

        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length switch
        {
            13 when digitos.StartsWith("55", StringComparison.Ordinal) =>
                $"+55 ({digitos[2..4]}) *****-{digitos[^4..]}",
            10 or 11 => $"({digitos[..2]}) *****-{digitos[^4..]}",
            _ => "***",
        };
    }
}
