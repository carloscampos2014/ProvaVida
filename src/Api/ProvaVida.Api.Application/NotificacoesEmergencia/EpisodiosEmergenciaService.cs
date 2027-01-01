using Microsoft.Extensions.Logging;

namespace ProvaVida.Api.Application.NotificacoesEmergencia;

/// <summary>
/// Implementação da máquina de estados dos episódios (Fase 7, task 7.5).
/// Toda tentativa é registrada antes do envio (trava de idempotência
/// RF-704.3) e atualizada com o desfecho; canal desativado conta como
/// falha para fallback/repetição, mas fica distinguível no histórico.
/// Log sem credencial nem corpo de mensagem; destino não é logado aqui
/// (os canais já logam mascarado).
/// </summary>
public sealed class EpisodiosEmergenciaService : IEpisodiosEmergenciaService
{
    private readonly IEpisodiosEmergenciaRepository _repository;
    private readonly IEmailEmergenciaService _email;
    private readonly IWhatsAppEmergenciaService _whatsApp;
    private readonly ISmsEmergenciaService _sms;
    private readonly ILigacaoEmergenciaService _ligacao;
    private readonly TimeProvider _relogio;
    private readonly ILogger<EpisodiosEmergenciaService> _logger;

    /// <summary>Inicializa o serviço com repositório, canais e relógio.</summary>
    public EpisodiosEmergenciaService(
        IEpisodiosEmergenciaRepository repository,
        IEmailEmergenciaService email,
        IWhatsAppEmergenciaService whatsApp,
        ISmsEmergenciaService sms,
        ILigacaoEmergenciaService ligacao,
        TimeProvider relogio,
        ILogger<EpisodiosEmergenciaService> logger)
    {
        _repository = repository;
        _email = email;
        _whatsApp = whatsApp;
        _sms = sms;
        _ligacao = ligacao;
        _relogio = relogio;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task ExecutarCicloAsync(CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();

        await ExecutarExpiracoesAsync(cancellationToken);
        await ExecutarRetriesLigacaoAsync(cancellationToken);
        await ProcessarRetornosPendentesAsync(cancellationToken);

        var ultimaDeteccao = await _repository.ObterUltimaDeteccaoAsync(cancellationToken);
        if (AgendamentoEmergencia.DeteccaoDevida(ultimaDeteccao, agora))
            await ExecutarDeteccaoAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task ExecutarDeteccaoAsync(CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var hoje = AgendamentoEmergencia.DataEmSaoPaulo(agora);
        var dataLimite = hoje.AddDays(-2);

        var candidatos = await _repository.ListarCandidatosDeteccaoAsync(
            dataLimite, agora, cancellationToken);

        foreach (var candidato in candidatos)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await AvaliarCandidatoAsync(candidato, dataLimite, hoje, agora, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Falha num usuário não derruba a detecção dos outros.
                _logger.LogError(
                    ex,
                    "Falha ao avaliar episódio do usuário {UsuarioId} (D {DataUltimoCheckin}).",
                    candidato.UsuarioId, candidato.DataUltimoCheckin);
            }
        }

        // Marca depois de avaliar: cair no meio e voltar repete a
        // detecção, e a idempotência no banco segura duplicidade.
        await _repository.RegistrarDeteccaoAsync(hoje, agora, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task ExecutarExpiracoesAsync(CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var expiradas = await _repository.ListarJanelasExpiradasAsync(agora, cancellationToken);

        foreach (var candidato in expiradas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (candidato.UsuarioVoltou)
                {
                    // Só check-in cancela na janela (regra do backup);
                    // heartbeat aqui não é sequer consultado.
                    await _repository.SalvarEstadoAsync(
                        candidato.UsuarioId, candidato.DataUltimoCheckin,
                        EstadosEpisodioEmergencia.Cancelado, null, null, agora,
                        cancellationToken);
                    _logger.LogInformation(
                        "Episódio do usuário {UsuarioId} cancelado: check-in dentro da janela.",
                        candidato.UsuarioId);
                    continue;
                }

                await AcionarContatoAsync(candidato, agora, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Falha ao expirar janela do usuário {UsuarioId} (D {DataUltimoCheckin}).",
                    candidato.UsuarioId, candidato.DataUltimoCheckin);
            }
        }
    }

    /// <inheritdoc/>
    public async Task ExecutarRetriesLigacaoAsync(CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var retries = await _repository.ListarRetriesLigacaoAsync(agora, cancellationToken);

        foreach (var candidato in retries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (candidato.UsuarioVoltou || candidato.TemCanalEntregue)
                {
                    // Voltou (ou algum canal entregou): não liga mais.
                    await _repository.SalvarEstadoAsync(
                        candidato.UsuarioId, candidato.DataUltimoCheckin,
                        EstadosEpisodioEmergencia.Disparado, null, null, agora,
                        cancellationToken);
                    continue;
                }

                // 2ª e última tentativa deste acionamento: o retry nunca
                // agenda uma terceira (RF-703.2).
                await LigarParaContatoAsync(candidato, agora, cancellationToken);
                await _repository.SalvarEstadoAsync(
                    candidato.UsuarioId, candidato.DataUltimoCheckin,
                    EstadosEpisodioEmergencia.Disparado, null, null, agora,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Falha na 2ª tentativa de ligação do usuário {UsuarioId}.",
                    candidato.UsuarioId);
            }
        }
    }

    /// <inheritdoc/>
    public async Task ProcessarRetornosPendentesAsync(
        CancellationToken cancellationToken = default)
    {
        var pendentes = await _repository.ListarRetornosPendentesAsync(cancellationToken);
        foreach (var candidato in pendentes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dataRetorno = candidato.DataUltimoCheckinAtual
                ?? AgendamentoEmergencia.DataEmSaoPaulo(_relogio.GetUtcNow());
            await EnviarRetornoAsync(candidato, dataRetorno, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task ProcessarRetornoAsync(
        Guid usuarioId,
        DateOnly dataRetorno,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidato = await _repository.ObterRetornoPendenteAsync(
                usuarioId, cancellationToken);
            if (candidato is null)
                return;

            await EnviarRetornoAsync(candidato, dataRetorno, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Best-effort fora do caminho crítico: o ciclo do worker
            // cobre a pendência depois (design da Fase 7).
            _logger.LogError(
                ex,
                "Falha no aviso de retorno do usuário {UsuarioId}; worker tenta de novo.",
                usuarioId);
        }
    }

    /// <inheritdoc/>
    public async Task<DateTimeOffset> CalcularProximoEventoAsync(
        CancellationToken cancellationToken = default)
    {
        var agora = _relogio.GetUtcNow();
        var pendente = await _repository.ObterProximoEventoPendenteAsync(cancellationToken);
        return AgendamentoEmergencia.ProximoEvento(agora, pendente);
    }

    // ── Detecção: camadas 1–2 e repetição ───────────────────────────────

    private async Task AvaliarCandidatoAsync(
        CandidatoEpisodioEmergencia candidato,
        DateOnly dataLimite,
        DateOnly hoje,
        DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        // Guardas de elegibilidade também no serviço (a consulta já
        // filtra; aqui é defesa e o que o teste unitário prova).
        if (candidato.DataUltimoCheckinAtual.HasValue
            && candidato.DataUltimoCheckinAtual.Value > dataLimite)
            return; // check-in ontem ou hoje: nenhum episódio (RF-701.3)
        if (!candidato.DataUltimoCheckinAtual.HasValue
            && candidato.CriadoEm > agora.AddHours(-48))
            return; // nunca fez check-in e a conta ainda não tem 48h
        if (candidato.UsuarioVoltou)
            return;

        if (candidato.Estado == EstadosEpisodioEmergencia.Disparado)
        {
            // Repetição (RF-704.2): só se nenhum canal entregou e ainda
            // não tentou hoje — detecção repetida no mesmo dia (ex.:
            // recuperação após reinício) não reenvia.
            if (candidato.TemCanalEntregue)
                return;
            if (candidato.UltimaTentativaAcionamentoEm.HasValue
                && AgendamentoEmergencia.DataEmSaoPaulo(
                    candidato.UltimaTentativaAcionamentoEm.Value) >= hoje)
                return;

            await AcionarContatoAsync(candidato, agora, cancellationToken);
            return;
        }

        if (candidato.Estado is EstadosEpisodioEmergencia.AguardandoResposta
            or EstadosEpisodioEmergencia.Cancelado)
            return; // quem trata é a expiração da janela

        // Camada 1: heartbeat nas últimas 24h suspende (reavalia amanhã).
        if (candidato.UltimoHeartbeatEm.HasValue
            && candidato.UltimoHeartbeatEm.Value
                >= agora - AgendamentoEmergencia.IdadeMaximaHeartbeat)
        {
            await _repository.SalvarEstadoAsync(
                candidato.UsuarioId, candidato.DataUltimoCheckin,
                EstadosEpisodioEmergencia.HeartbeatAtivo, null, null, agora,
                cancellationToken);
            return;
        }

        // Camada 2: avisa o próprio usuário e abre a janela de 6h.
        var janelaExpira = agora + AgendamentoEmergencia.JanelaGraca;
        await _repository.SalvarEstadoAsync(
            candidato.UsuarioId, candidato.DataUltimoCheckin,
            EstadosEpisodioEmergencia.AguardandoResposta, janelaExpira, null,
            agora, cancellationToken);

        await Task.WhenAll(
            EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.AvisoUsuario,
                CanaisNotificacaoEmergencia.Email, tentativa: 1,
                candidato.Email, agora,
                async ct =>
                {
                    var r = await _email.EnviarAvisoUsuarioAsync(
                        candidato.Email, candidato.Nome, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken),
            EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.AvisoUsuario,
                CanaisNotificacaoEmergencia.WhatsApp, tentativa: 1,
                candidato.Whatsapp, agora,
                async ct =>
                {
                    var r = await _whatsApp.EnviarAvisoUsuarioAsync(
                        candidato.Whatsapp, candidato.Nome, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken));

        _logger.LogInformation(
            "Usuário {UsuarioId} avisado (camada 2); janela de graça até {JanelaExpiraEm}.",
            candidato.UsuarioId, janelaExpira);
    }

    // ── Camada 3: acionamento do contato ────────────────────────────────

    private async Task AcionarContatoAsync(
        CandidatoEpisodioEmergencia candidato,
        DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        var rodada = candidato.MaiorTentativaAcionamento + 1;
        var d = candidato.DataUltimoCheckin;

        // E-mail + WhatsApp + SMS em paralelo (RF-703.1); timeout por
        // canal é da implementação de cada canal (30s).
        var resultados = await Task.WhenAll(
            EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Acionamento,
                CanaisNotificacaoEmergencia.Email, rodada,
                candidato.ContatoEmergenciaEmail, agora,
                async ct =>
                {
                    var r = await _email.EnviarAcionamentoContatoAsync(
                        candidato.ContatoEmergenciaEmail, candidato.Nome, d, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken),
            EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Acionamento,
                CanaisNotificacaoEmergencia.WhatsApp, rodada,
                candidato.ContatoEmergenciaWhatsapp, agora,
                async ct =>
                {
                    var r = await _whatsApp.EnviarAcionamentoContatoAsync(
                        candidato.ContatoEmergenciaWhatsapp, candidato.Nome, d, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken),
            EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Acionamento,
                CanaisNotificacaoEmergencia.Sms, rodada,
                candidato.ContatoEmergenciaWhatsapp, agora,
                async ct =>
                {
                    var r = await _sms.EnviarAcionamentoContatoAsync(
                        candidato.ContatoEmergenciaWhatsapp, candidato.Nome, d, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken));

        if (resultados.Any(entregue => entregue) || candidato.TemCanalEntregue)
        {
            await _repository.SalvarEstadoAsync(
                candidato.UsuarioId, d,
                EstadosEpisodioEmergencia.Disparado, null, null, agora,
                cancellationToken);
            _logger.LogInformation(
                "Contato de emergência do usuário {UsuarioId} acionado (rodada {Rodada}).",
                candidato.UsuarioId, rodada);
            return;
        }

        // Os três falharam: ligação é o fallback (RF-703.2), 1ª tentativa
        // agora e 2ª agendada se não entregar.
        var ligacaoEntregue = await LigarParaContatoAsync(candidato, agora, cancellationToken);
        await _repository.SalvarEstadoAsync(
            candidato.UsuarioId, d,
            EstadosEpisodioEmergencia.Disparado, null,
            ligacaoEntregue ? null : agora + AgendamentoEmergencia.EspacamentoLigacao,
            agora, cancellationToken);
        _logger.LogWarning(
            "Acionamento do usuário {UsuarioId}: três canais falharam; ligação {Resultado}.",
            candidato.UsuarioId, ligacaoEntregue ? "atendida" : "sem entrega, 2ª tentativa agendada");
    }

    /// <returns><c>true</c> se a pessoa atendeu.</returns>
    private async Task<bool> LigarParaContatoAsync(
        CandidatoEpisodioEmergencia candidato,
        DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        var tentativa = candidato.MaiorTentativaLigacao + 1;
        return await EnviarComRegistroAsync(
            candidato, TiposNotificacaoEmergencia.Acionamento,
            CanaisNotificacaoEmergencia.Ligacao, tentativa,
            candidato.ContatoEmergenciaWhatsapp, agora,
            async ct =>
            {
                var r = await _ligacao.LigarAcionamentoContatoAsync(
                    candidato.ContatoEmergenciaWhatsapp, candidato.Nome,
                    candidato.DataUltimoCheckin, ct);
                return r.Status switch
                {
                    StatusLigacaoEmergencia.Atendida =>
                        (StatusTentativaEmergencia.Enviado, r.ProvedorId, r.Erro),
                    StatusLigacaoEmergencia.Desativado =>
                        (StatusTentativaEmergencia.Desativado, r.ProvedorId, r.Erro),
                    // Não atendida (incl. caixa postal) e falha contam
                    // como não entregue; o motivo fica no erro.
                    _ => (StatusTentativaEmergencia.Falhou, r.ProvedorId, r.Erro),
                };
            },
            cancellationToken);
    }

    // ── Aviso de retorno (RF-705) ────────────────────────────────────────

    private async Task EnviarRetornoAsync(
        CandidatoEpisodioEmergencia candidato,
        DateOnly dataRetorno,
        CancellationToken cancellationToken)
    {
        var agora = _relogio.GetUtcNow();
        var hoje = AgendamentoEmergencia.DataEmSaoPaulo(agora);

        // Repetição do retorno só no dia seguinte e só se nenhum canal
        // entregou ainda (a consulta já exclui retorno entregue).
        if (candidato.MaiorTentativaRetorno > 0
            && candidato.UltimaTentativaRetornoEm.HasValue
            && AgendamentoEmergencia.DataEmSaoPaulo(
                candidato.UltimaTentativaRetornoEm.Value) >= hoje)
            return;

        var rodada = candidato.MaiorTentativaRetorno + 1;
        var envios = new List<Task<bool>>();

        // Só os canais que confirmaram no acionamento (RF-705.3).
        // Ligação atendida não tem aviso de retorno por voz.
        if (candidato.CanaisEntregues.Contains(CanaisNotificacaoEmergencia.Email))
        {
            envios.Add(EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Retorno,
                CanaisNotificacaoEmergencia.Email, rodada,
                candidato.ContatoEmergenciaEmail, agora,
                async ct =>
                {
                    var r = await _email.EnviarRetornoContatoAsync(
                        candidato.ContatoEmergenciaEmail, candidato.Nome, dataRetorno, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken));
        }

        if (candidato.CanaisEntregues.Contains(CanaisNotificacaoEmergencia.WhatsApp))
        {
            envios.Add(EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Retorno,
                CanaisNotificacaoEmergencia.WhatsApp, rodada,
                candidato.ContatoEmergenciaWhatsapp, agora,
                async ct =>
                {
                    var r = await _whatsApp.EnviarRetornoContatoAsync(
                        candidato.ContatoEmergenciaWhatsapp, candidato.Nome, dataRetorno, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken));
        }

        if (candidato.CanaisEntregues.Contains(CanaisNotificacaoEmergencia.Sms))
        {
            envios.Add(EnviarComRegistroAsync(
                candidato, TiposNotificacaoEmergencia.Retorno,
                CanaisNotificacaoEmergencia.Sms, rodada,
                candidato.ContatoEmergenciaWhatsapp, agora,
                async ct =>
                {
                    var r = await _sms.EnviarRetornoContatoAsync(
                        candidato.ContatoEmergenciaWhatsapp, candidato.Nome, dataRetorno, ct);
                    return (StatusDe(r.Status), r.ProvedorId, r.Erro);
                },
                cancellationToken));
        }

        if (envios.Count == 0)
            return;

        var resultados = await Task.WhenAll(envios);
        if (resultados.Any(entregue => entregue))
        {
            _logger.LogInformation(
                "Aviso de retorno do usuário {UsuarioId} enviado ao contato.",
                candidato.UsuarioId);
        }
    }

    // ── Registro antes do envio (trava) + desfecho ──────────────────────

    /// <returns><c>true</c> se o canal confirmou entrega nesta tentativa.</returns>
    private async Task<bool> EnviarComRegistroAsync(
        CandidatoEpisodioEmergencia candidato,
        string tipo,
        string canal,
        int tentativa,
        string destino,
        DateTimeOffset agora,
        Func<CancellationToken, Task<(string Status, string? ProvedorId, string? Erro)>> enviar,
        CancellationToken cancellationToken)
    {
        var registrou = await _repository.TentarRegistrarTentativaAsync(
            new TentativaEmergencia(
                candidato.UsuarioId, candidato.DataUltimoCheckin,
                tipo, canal, tentativa, destino, agora),
            cancellationToken);

        if (!registrou)
        {
            // Unicidade conflitou: já tratado (outro ciclo ou processo
            // morto no meio, status 'tentando' = falha). Não reenvia.
            _logger.LogWarning(
                "Tentativa já registrada e pulada: usuário {UsuarioId}, {Tipo}/{Canal} #{Tentativa}.",
                candidato.UsuarioId, tipo, canal, tentativa);
            return false;
        }

        var (status, provedorId, erro) = await enviar(cancellationToken);

        await _repository.AtualizarTentativaAsync(
            candidato.UsuarioId, candidato.DataUltimoCheckin,
            tipo, canal, tentativa, status, provedorId, erro,
            _relogio.GetUtcNow(), cancellationToken);

        return status == StatusTentativaEmergencia.Enviado;
    }

    private static string StatusDe(StatusEnvioEmail status) => status switch
    {
        StatusEnvioEmail.Enviado => StatusTentativaEmergencia.Enviado,
        StatusEnvioEmail.Desativado => StatusTentativaEmergencia.Desativado,
        _ => StatusTentativaEmergencia.Falhou,
    };

    private static string StatusDe(StatusEnvioWhatsApp status) => status switch
    {
        StatusEnvioWhatsApp.Enviado => StatusTentativaEmergencia.Enviado,
        StatusEnvioWhatsApp.Desativado => StatusTentativaEmergencia.Desativado,
        _ => StatusTentativaEmergencia.Falhou,
    };

    private static string StatusDe(StatusEnvioSms status) => status switch
    {
        StatusEnvioSms.Enviado => StatusTentativaEmergencia.Enviado,
        StatusEnvioSms.Desativado => StatusTentativaEmergencia.Desativado,
        _ => StatusTentativaEmergencia.Falhou,
    };
}
