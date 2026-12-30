using Microsoft.Extensions.Logging;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Mobile.Application.Lembretes;

/// <summary>
/// Implementação de <see cref="ILembreteCheckinService"/>.
/// </summary>
/// <remarks>
/// O relógio é o <see cref="TimeProvider"/> da BCL injetado (o projeto mobile
/// não tinha padrão de clock próprio; nada de <c>DateTime.Now</c> direto nas
/// regras). "Hoje" é a data local do aparelho, a mesma noção do check-in.
/// </remarks>
public class LembreteCheckinService : ILembreteCheckinService
{
    private readonly ICheckinRepository _checkinRepository;
    private readonly IEstadoLembretesStore _estadoStore;
    private readonly IAgendadorLembretes _agendador;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LembreteCheckinService> _logger;

    public LembreteCheckinService(
        ICheckinRepository checkinRepository,
        IEstadoLembretesStore estadoStore,
        IAgendadorLembretes agendador,
        TimeProvider timeProvider,
        ILogger<LembreteCheckinService> logger)
    {
        _checkinRepository = checkinRepository;
        _estadoStore = estadoStore;
        _agendador = agendador;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public IReadOnlyList<LembreteAgendado> CalcularProximosAlarmes(
        DateOnly? ultimoCheckin,
        DateOnly? primeiroLogin,
        DateTime agoraLocal)
    {
        var hoje = DateOnly.FromDateTime(agoraLocal);
        var d = ultimoCheckin ?? primeiroLogin ?? hoje;

        var alarmes = new List<LembreteAgendado>();

        // Lembrete diário (20h): próximo dia sem check-in, nunca depois de D+2.
        // No dia D houve check-in (ou é o primeiro login), então o primeiro
        // candidato é D+1; se hoje já passou das 20h, o candidato anda um dia.
        var diaDiario = hoje > d ? hoje : d.AddDays(1);
        var instanteDiario = diaDiario.ToDateTime(
            new TimeOnly(LembretesCheckinConstantes.HoraLembreteDiario, 0));
        if (instanteDiario <= agoraLocal)
        {
            diaDiario = diaDiario.AddDays(1);
            instanteDiario = diaDiario.ToDateTime(
                new TimeOnly(LembretesCheckinConstantes.HoraLembreteDiario, 0));
        }

        if (diaDiario <= d.AddDays(2))
            alarmes.Add(new LembreteAgendado(TipoLembrete.Diario, instanteDiario));

        // Lembrete do segundo dia (21h de D+2), uma única vez.
        var instanteSegundoDia = d.AddDays(2).ToDateTime(
            new TimeOnly(LembretesCheckinConstantes.HoraLembreteSegundoDia, 0));
        if (instanteSegundoDia > agoraLocal)
            alarmes.Add(new LembreteAgendado(TipoLembrete.SegundoDia, instanteSegundoDia));

        return alarmes;
    }

    /// <inheritdoc/>
    public async Task RecalcularAsync(Guid usuarioId)
    {
        try
        {
            var agoraLocal = _timeProvider.GetLocalNow().DateTime;
            var hoje = DateOnly.FromDateTime(agoraLocal);

            var estado = _estadoStore.Ler();
            if (estado.UsuarioId != usuarioId)
            {
                // Troca de conta no aparelho: sem resíduo da anterior (RF-605.3).
                estado = new EstadoLembretes { UsuarioId = usuarioId };
            }

            estado.PrimeiroLogin ??= hoje;
            var (leituraOk, ultimoCheckin) = await ObterUltimoCheckinAsync(usuarioId);
            if (leituraOk)
                estado.UltimoCheckin = ultimoCheckin;
            _estadoStore.Salvar(estado);

            var alarmes = CalcularProximosAlarmes(
                estado.UltimoCheckin, estado.PrimeiroLogin, agoraLocal);
            await _agendador.AgendarAsync(alarmes);

            _logger.LogInformation(
                "Lembretes recalculados para usuário {UsuarioId}: {Quantidade} alarme(s).",
                usuarioId, alarmes.Count);
        }
        catch (Exception ex)
        {
            // Best-effort: lembrete nunca bloqueia login, check-in ou abertura.
            _logger.LogError(ex, "Erro ao recalcular lembretes do usuário {UsuarioId}.", usuarioId);
        }
    }

    /// <inheritdoc/>
    public async Task CancelarAsync(bool apagarEstado)
    {
        try
        {
            await _agendador.CancelarTodosAsync();
            if (apagarEstado)
                _estadoStore.Limpar();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao cancelar lembretes (apagarEstado={ApagarEstado}).", apagarEstado);
        }
    }

    private async Task<(bool LeituraOk, DateOnly? UltimoCheckin)> ObterUltimoCheckinAsync(Guid usuarioId)
    {
        var resultado = await _checkinRepository.GetByUsuarioIdAsync(usuarioId);
        if (!resultado.Success || resultado.Data is null)
        {
            _logger.LogWarning(
                "Não foi possível ler check-ins do usuário {UsuarioId} para os lembretes: {Erro}",
                usuarioId, resultado.MessageErro);
            return (false, null);
        }

        DateOnly? ultimo = null;
        foreach (var checkin in resultado.Data)
        {
            if (ultimo is null || checkin.Data > ultimo.Value)
                ultimo = checkin.Data;
        }

        return (true, ultimo);
    }
}
