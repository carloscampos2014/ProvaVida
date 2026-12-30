namespace ProvaVida.Shared.Dtos;

/// <summary>
/// Dados para alteração de conta do usuário autenticado.
/// </summary>
/// <remarks>
/// <see cref="SenhaHashAnterior"/> é obrigatório como confirmação de identidade.
/// Se <see cref="SenhaHashNova"/> for fornecida, a senha será alterada e todos os
/// refresh tokens deste usuário serão revogados, forçando re-autenticação em outro device.
/// </remarks>
public record AlterarContaRequest(
    string Nome,
    string Whatsapp,
    string ContatoEmergenciaNome,
    string ContatoEmergenciaEmail,
    string ContatoEmergenciaWhatsapp,
    string SenhaHashAnterior,
    string? SenhaHashNova = null
);
