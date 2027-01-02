using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using ProvaVida.Api.Application.Commands;
using ProvaVida.Api.Application.Services;
using ProvaVida.Api.Web.Controllers;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Dtos;
using ProvaVida.Shared.Entities;

namespace ProvaVida.Api.Tests.Controllers;

/// <summary>
/// Testes do <see cref="AccountController"/> focados na extração do ID do usuário
/// das claims do JWT.
/// </summary>
/// <remarks>
/// Regressão: o JwtTokenService emite <see cref="ClaimTypes.NameIdentifier"/> e,
/// com o mapeamento inbound padrão do JwtBearer, a claim chega nesse formato.
/// O controller procurava só por "sub"/"nameid" e retornava 401 ("Sessão inválida")
/// mesmo com token válido e recém-emitido, enquanto o check-in funcionava.
/// </remarks>
public class AccountControllerTests
{
    private readonly Mock<IAlterarContaCommandService> _alterarContaServiceMock;
    private readonly Mock<IExcluirContaCommandService> _excluirContaServiceMock;
    private readonly AccountController _controller;

    public AccountControllerTests()
    {
        _alterarContaServiceMock = new Mock<IAlterarContaCommandService>();
        _excluirContaServiceMock = new Mock<IExcluirContaCommandService>();
        _controller = new AccountController(
            _alterarContaServiceMock.Object,
            _excluirContaServiceMock.Object,
            Mock.Of<ILogger<AccountController>>());
    }

    private void AutenticarComo(Guid usuarioId)
    {
        // Formato real emitido pelo JwtTokenService e entregue pelo JwtBearer.
        var identity = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId.ToString()) },
            authenticationType: "Bearer");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    [Fact]
    public async Task AlterarConta_ComClaimNameIdentifier_NaoDeveRetornar401()
    {
        // Arrange
        var usuarioId = Guid.NewGuid();
        AutenticarComo(usuarioId);

        var usuario = new Usuario
        {
            Id = usuarioId,
            Nome = "Nome Novo",
            Email = "carlos@exemplo.com",
            Whatsapp = "11987654321",
            SenhaHash = "hash",
            CriadoEm = DateTimeOffset.UtcNow,
            AtualizadoEm = DateTimeOffset.UtcNow
        };

        _alterarContaServiceMock
            .Setup(s => s.ExecuteAsync(usuarioId, It.IsAny<AlterarContaCommand>()))
            .ReturnsAsync(Result<Usuario>.Ok(usuario));

        var request = new AlterarContaRequest("Nome Novo", "11987654321", "Contato Novo", "contato.novo@exemplo.com", "11987654323", "hash-anterior");

        // Act
        var resultado = await _controller.AlterarConta(request);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _alterarContaServiceMock.Verify(
            s => s.ExecuteAsync(usuarioId, It.IsAny<AlterarContaCommand>()), Times.Once);
    }

    [Fact]
    public async Task ExcluirConta_ComClaimNameIdentifier_NaoDeveRetornar401()
    {
        // Arrange
        var usuarioId = Guid.NewGuid();
        AutenticarComo(usuarioId);

        _excluirContaServiceMock
            .Setup(s => s.ExecuteAsync(usuarioId, It.IsAny<ExcluirContaCommand>()))
            .ReturnsAsync(Result.Ok());

        var request = new ExcluirContaRequest("hash-anterior");

        // Act
        var resultado = await _controller.ExcluirConta(request);

        // Assert
        resultado.Should().BeOfType<NoContentResult>();
        _excluirContaServiceMock.Verify(
            s => s.ExecuteAsync(usuarioId, It.IsAny<ExcluirContaCommand>()), Times.Once);
    }

    [Fact]
    public async Task AlterarConta_SemClaimDeUsuario_DeveRetornar401()
    {
        // Arrange
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };

        var request = new AlterarContaRequest("Nome Novo", "11987654321", "Contato Novo", "contato.novo@exemplo.com", "11987654323", "hash-anterior");

        // Act
        var resultado = await _controller.AlterarConta(request);

        // Assert
        resultado.Should().BeOfType<UnauthorizedObjectResult>();
        _alterarContaServiceMock.Verify(
            s => s.ExecuteAsync(It.IsAny<Guid>(), It.IsAny<AlterarContaCommand>()), Times.Never);
    }
}
