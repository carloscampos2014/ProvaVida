using FluentAssertions;
using FluentValidation.TestHelper;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Validators;

namespace ProvaVida.Api.Tests.UseCases;

/// <summary>
/// Testes unitários para <see cref="EnviarHeartbeatValidator"/>.
/// </summary>
public class EnviarHeartbeatValidatorTests
{
    private readonly EnviarHeartbeatValidator _validator = new();

    private EnviarHeartbeatCommand ComandoValido() =>
        new(
            UsuarioId: Guid.NewGuid(),
            RecebidoEm: DateTime.UtcNow.AddHours(-1)
        );

    [Fact]
    public async Task EnviarHeartbeatValidator_ComDadosValidos_DevePassar()
    {
        var result = await _validator.TestValidateAsync(ComandoValido());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task EnviarHeartbeatValidator_ComUsuarioIdVazio_DeveFalhar()
    {
        var command = ComandoValido() with { UsuarioId = Guid.Empty };
        var result = await _validator.TestValidateAsync(command);
        result.ShouldHaveValidationErrorFor(x => x.UsuarioId);
    }

    [Fact]
    public async Task EnviarHeartbeatValidator_ComRecebidoEmNoFuturo_DeveFalhar()
    {
        var command = ComandoValido() with { RecebidoEm = DateTime.UtcNow.AddHours(1) };
        var result = await _validator.TestValidateAsync(command);
        result.ShouldHaveValidationErrorFor(x => x.RecebidoEm);
    }

    [Fact]
    public async Task EnviarHeartbeatValidator_ComRecebidoEmVazio_DeveFalhar()
    {
        var command = new EnviarHeartbeatCommand(
            UsuarioId: Guid.NewGuid(),
            RecebidoEm: DateTime.MinValue
        );
        var result = await _validator.TestValidateAsync(command);
        result.ShouldHaveValidationErrorFor(x => x.RecebidoEm);
    }
}