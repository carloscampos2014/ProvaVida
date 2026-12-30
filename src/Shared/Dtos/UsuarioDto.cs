namespace ProvaVida.Shared.Dtos;

/// <summary>
/// DTO para retornar dados públicos de usuário sem informações sensíveis.
/// </summary>
/// <remarks>
/// Nunca inclui senha, hash ou salt. Usado em respostas de API como resultado
/// de operações de alteração de conta e após login.
/// </remarks>
public record UsuarioDto(
    Guid Id,
    string Nome,
    string Email,
    string Whatsapp,
    string ContatoEmergenciaNome,
    string ContatoEmergenciaEmail,
    string ContatoEmergenciaWhatsapp,
    DateTimeOffset CriadoEm,
    DateTimeOffset AtualizadoEm
);
