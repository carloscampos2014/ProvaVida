using Dapper;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Api.Infrastructure.Repositories;

/// <summary>
/// Repositório PostgreSQL dos episódios de emergência (Fase 7, task 7.5)
/// sobre <c>notificacoes_emergencia</c> (V006), via Dapper. A unicidade
/// <c>(usuario_id, data_ultimo_checkin, tipo, canal, tentativa)</c> é a
/// trava de idempotência (RF-704.3).
/// </summary>
public sealed class PostgresEpisodiosEmergenciaRepository
    : IEpisodiosEmergenciaRepository, IHistoricoNotificacoesEmergenciaRepository
{
    private readonly IDbConnectionFactory _factory;

    /// <summary>Inicializa com a fábrica de conexões PostgreSQL.</summary>
    public PostgresEpisodiosEmergenciaRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
        SqlMapper.AddTypeHandler(new DateOnlyTypeHandler());
    }

    // Base por usuário: D (maior checkins.data, ou data de criação da
    // conta em SP se nunca fez check-in), check-in atual e último
    // heartbeat. Sem N+1: a consulta já traz usuário + contato.
    private const string CteBase = @"
        WITH base AS (
            SELECT u.id, u.nome, u.email, u.whatsapp,
                   u.contato_emergencia_nome,
                   u.contato_emergencia_email,
                   u.contato_emergencia_whatsapp,
                   u.criado_em,
                   (SELECT MAX(c.data) FROM checkins c
                     WHERE c.usuario_id = u.id) AS data_atual,
                   COALESCE(
                       (SELECT MAX(c.data) FROM checkins c
                         WHERE c.usuario_id = u.id),
                       (u.criado_em AT TIME ZONE 'America/Sao_Paulo')::date
                   ) AS d,
                   (SELECT MAX(h.recebido_em) FROM heartbeats h
                     WHERE h.usuario_id = u.id) AS ultimo_heartbeat
            FROM usuarios u
        )";

    // Colunas do candidato; {0} é a expressão do D do episódio:
    // b.d na detecção, e.data_ultimo_checkin nas consultas por episódio.
    private const string ColunasCandidato = @"
        SELECT b.id AS UsuarioId,
               b.nome AS Nome,
               b.email AS Email,
               b.whatsapp AS Whatsapp,
               b.contato_emergencia_nome AS ContatoEmergenciaNome,
               b.contato_emergencia_email AS ContatoEmergenciaEmail,
               b.contato_emergencia_whatsapp AS ContatoEmergenciaWhatsapp,
               {0} AS DataUltimoCheckin,
               b.data_atual AS DataUltimoCheckinAtual,
               b.criado_em AS CriadoEm,
               b.ultimo_heartbeat AS UltimoHeartbeatEm,
               e.status AS Estado,
               e.janela_expira_em AS JanelaExpiraEm,
               e.proxima_tentativa_em AS ProximaTentativaEm,
               EXISTS (
                   SELECT 1 FROM notificacoes_emergencia t
                   WHERE t.usuario_id = b.id
                     AND t.data_ultimo_checkin = {0}
                     AND t.tipo = 'acionamento'
                     AND t.status = 'enviado'
               ) AS TemCanalEntregue,
               (SELECT string_agg(DISTINCT t.canal, ',')
                  FROM notificacoes_emergencia t
                 WHERE t.usuario_id = b.id
                   AND t.data_ultimo_checkin = {0}
                   AND t.tipo = 'acionamento'
                   AND t.status = 'enviado') AS CanaisEntreguesCsv,
               COALESCE((
                   SELECT MAX(t.tentativa) FROM notificacoes_emergencia t
                   WHERE t.usuario_id = b.id
                     AND t.data_ultimo_checkin = {0}
                     AND t.tipo = 'acionamento'
                     AND t.canal <> 'ligacao'), 0) AS MaiorTentativaAcionamento,
               COALESCE((
                   SELECT MAX(t.tentativa) FROM notificacoes_emergencia t
                   WHERE t.usuario_id = b.id
                     AND t.data_ultimo_checkin = {0}
                     AND t.tipo = 'acionamento'
                     AND t.canal = 'ligacao'), 0) AS MaiorTentativaLigacao,
               COALESCE((
                   SELECT MAX(t.tentativa) FROM notificacoes_emergencia t
                   WHERE t.usuario_id = b.id
                     AND t.data_ultimo_checkin = {0}
                     AND t.tipo = 'retorno'), 0) AS MaiorTentativaRetorno,
               (SELECT MAX(t.criado_em) FROM notificacoes_emergencia t
                 WHERE t.usuario_id = b.id
                   AND t.data_ultimo_checkin = {0}
                   AND t.tipo = 'acionamento') AS UltimaTentativaAcionamentoEm,
               (SELECT MAX(t.criado_em) FROM notificacoes_emergencia t
                 WHERE t.usuario_id = b.id
                   AND t.data_ultimo_checkin = {0}
                   AND t.tipo = 'retorno') AS UltimaTentativaRetornoEm
        FROM base b";

    private static string SqlCandidatos(string expressaoD, string juncaoEWhere) =>
        CteBase + " " + string.Format(ColunasCandidato, expressaoD) + " " + juncaoEWhere;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CandidatoEpisodioEmergencia>>
        ListarCandidatosDeteccaoAsync(
            DateOnly dataLimite,
            DateTimeOffset agora,
            CancellationToken cancellationToken = default)
    {
        var sql = SqlCandidatos("b.d", @"
            LEFT JOIN notificacoes_emergencia e
                   ON e.usuario_id = b.id
                  AND e.data_ultimo_checkin = b.d
                  AND e.tipo = 'episodio'
            WHERE (
                    (b.data_atual IS NOT NULL AND b.d <= @DataLimite)
                    OR (b.data_atual IS NULL AND b.criado_em <= @LimiteContaSemCheckin)
                  )
              AND (e.status IS NULL OR e.status IN ('heartbeat_ativo', 'disparado'))
              AND NOT (
                    e.status = 'disparado'
                    AND EXISTS (
                        SELECT 1 FROM notificacoes_emergencia t
                        WHERE t.usuario_id = b.id
                          AND t.data_ultimo_checkin = b.d
                          AND t.tipo = 'acionamento'
                          AND t.status = 'enviado')
                  )
            ORDER BY b.criado_em");

        using var conn = _factory.Create();
        var itens = await conn.QueryAsync<CandidatoEpisodioEmergencia>(
            new CommandDefinition(
                sql,
                new
                {
                    DataLimite = dataLimite,
                    LimiteContaSemCheckin = agora.AddHours(-48),
                },
                cancellationToken: cancellationToken));
        return itens.AsList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CandidatoEpisodioEmergencia>>
        ListarJanelasExpiradasAsync(
            DateTimeOffset agora,
            CancellationToken cancellationToken = default)
    {
        var sql = SqlCandidatos("e.data_ultimo_checkin", @"
            JOIN notificacoes_emergencia e
              ON e.usuario_id = b.id
             AND e.tipo = 'episodio'
            WHERE e.status = 'aguardando_resposta'
              AND e.janela_expira_em <= @Agora
            ORDER BY e.janela_expira_em");

        using var conn = _factory.Create();
        var itens = await conn.QueryAsync<CandidatoEpisodioEmergencia>(
            new CommandDefinition(
                sql, new { Agora = agora }, cancellationToken: cancellationToken));
        return itens.AsList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CandidatoEpisodioEmergencia>>
        ListarRetriesLigacaoAsync(
            DateTimeOffset agora,
            CancellationToken cancellationToken = default)
    {
        var sql = SqlCandidatos("e.data_ultimo_checkin", @"
            JOIN notificacoes_emergencia e
              ON e.usuario_id = b.id
             AND e.tipo = 'episodio'
            WHERE e.status = 'disparado'
              AND e.proxima_tentativa_em <= @Agora
              AND NOT EXISTS (
                    SELECT 1 FROM notificacoes_emergencia t
                    WHERE t.usuario_id = b.id
                      AND t.data_ultimo_checkin = e.data_ultimo_checkin
                      AND t.tipo = 'acionamento'
                      AND t.status = 'enviado')
            ORDER BY e.proxima_tentativa_em");

        using var conn = _factory.Create();
        var itens = await conn.QueryAsync<CandidatoEpisodioEmergencia>(
            new CommandDefinition(
                sql, new { Agora = agora }, cancellationToken: cancellationToken));
        return itens.AsList();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CandidatoEpisodioEmergencia>>
        ListarRetornosPendentesAsync(CancellationToken cancellationToken = default)
    {
        var sql = SqlCandidatos("e.data_ultimo_checkin", SqlRetornoPendente + @"
            ORDER BY e.data_ultimo_checkin");

        using var conn = _factory.Create();
        var itens = await conn.QueryAsync<CandidatoEpisodioEmergencia>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));
        return itens.AsList();
    }

    /// <inheritdoc/>
    public async Task<CandidatoEpisodioEmergencia?> ObterRetornoPendenteAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default)
    {
        var sql = SqlCandidatos("e.data_ultimo_checkin", SqlRetornoPendente + @"
              AND b.id = @UsuarioId
            ORDER BY e.data_ultimo_checkin DESC
            LIMIT 1");

        using var conn = _factory.Create();
        return await conn.QueryFirstOrDefaultAsync<CandidatoEpisodioEmergencia>(
            new CommandDefinition(
                sql, new { UsuarioId = usuarioId },
                cancellationToken: cancellationToken));
    }

    private const string SqlRetornoPendente = @"
            JOIN notificacoes_emergencia e
              ON e.usuario_id = b.id
             AND e.tipo = 'episodio'
            WHERE e.status = 'disparado'
              AND b.data_atual > e.data_ultimo_checkin
              AND EXISTS (
                    SELECT 1 FROM notificacoes_emergencia t
                    WHERE t.usuario_id = b.id
                      AND t.data_ultimo_checkin = e.data_ultimo_checkin
                      AND t.tipo = 'acionamento'
                      AND t.status = 'enviado')
              AND NOT EXISTS (
                    SELECT 1 FROM notificacoes_emergencia t
                    WHERE t.usuario_id = b.id
                      AND t.data_ultimo_checkin = e.data_ultimo_checkin
                      AND t.tipo = 'retorno'
                      AND t.status = 'enviado')";

    /// <inheritdoc/>
    public async Task SalvarEstadoAsync(
        Guid usuarioId,
        DateOnly dataUltimoCheckin,
        string estado,
        DateTimeOffset? janelaExpiraEm,
        DateTimeOffset? proximaTentativaEm,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            INSERT INTO notificacoes_emergencia (
                usuario_id, data_ultimo_checkin, tipo, canal, tentativa,
                destino, status, janela_expira_em, proxima_tentativa_em,
                criado_em, atualizado_em)
            VALUES (
                @UsuarioId, @DataUltimoCheckin, 'episodio', 'nenhum', 1,
                NULL, @Estado, @JanelaExpiraEm, @ProximaTentativaEm,
                @Agora, @Agora)
            ON CONFLICT (usuario_id, data_ultimo_checkin, tipo, canal, tentativa)
            DO UPDATE SET
                status = EXCLUDED.status,
                janela_expira_em = EXCLUDED.janela_expira_em,
                proxima_tentativa_em = EXCLUDED.proxima_tentativa_em,
                atualizado_em = EXCLUDED.atualizado_em";

        using var conn = _factory.Create();
        await conn.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                UsuarioId = usuarioId,
                DataUltimoCheckin = dataUltimoCheckin,
                Estado = estado,
                JanelaExpiraEm = janelaExpiraEm,
                ProximaTentativaEm = proximaTentativaEm,
                Agora = agora,
            },
            cancellationToken: cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<bool> TentarRegistrarTentativaAsync(
        TentativaEmergencia tentativa,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            INSERT INTO notificacoes_emergencia (
                usuario_id, data_ultimo_checkin, tipo, canal, tentativa,
                destino, status, criado_em, atualizado_em)
            VALUES (
                @UsuarioId, @DataUltimoCheckin, @Tipo, @Canal, @Tentativa,
                @Destino, 'tentando', @Agora, @Agora)
            ON CONFLICT (usuario_id, data_ultimo_checkin, tipo, canal, tentativa)
            DO NOTHING";

        using var conn = _factory.Create();
        var afetadas = await conn.ExecuteAsync(new CommandDefinition(
            sql, tentativa, cancellationToken: cancellationToken));
        return afetadas > 0;
    }

    /// <inheritdoc/>
    public async Task AtualizarTentativaAsync(
        Guid usuarioId,
        DateOnly dataUltimoCheckin,
        string tipo,
        string canal,
        int tentativa,
        string status,
        string? provedorId,
        string? erro,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            UPDATE notificacoes_emergencia
               SET status = @Status,
                   provedor_id = @ProvedorId,
                   erro = @Erro,
                   atualizado_em = @Agora
             WHERE usuario_id = @UsuarioId
               AND data_ultimo_checkin = @DataUltimoCheckin
               AND tipo = @Tipo
               AND canal = @Canal
               AND tentativa = @Tentativa";

        using var conn = _factory.Create();
        await conn.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                UsuarioId = usuarioId,
                DataUltimoCheckin = dataUltimoCheckin,
                Tipo = tipo,
                Canal = canal,
                Tentativa = tentativa,
                Status = status,
                ProvedorId = provedorId,
                Erro = erro,
                Agora = agora,
            },
            cancellationToken: cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<DateTimeOffset?> ObterProximoEventoPendenteAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT MIN(menor) FROM (
                SELECT MIN(janela_expira_em) AS menor
                  FROM notificacoes_emergencia
                 WHERE tipo = 'episodio' AND status = 'aguardando_resposta'
                UNION ALL
                SELECT MIN(proxima_tentativa_em) AS menor
                  FROM notificacoes_emergencia
                 WHERE tipo = 'episodio' AND status = 'disparado'
            ) pendentes";

        using var conn = _factory.Create();
        // TIMESTAMPTZ volta como DateTime (UTC) no escalar do Dapper.
        var menor = await conn.QueryFirstOrDefaultAsync<DateTime?>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));
        return menor.HasValue
            ? new DateTimeOffset(
                DateTime.SpecifyKind(menor.Value, DateTimeKind.Utc), TimeSpan.Zero)
            : null;
    }

    /// <inheritdoc/>
    public async Task<DateOnly?> ObterUltimaDeteccaoAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT ultima_deteccao
              FROM notificacoes_emergencia_worker_estado
             WHERE id = 1
               AND ultima_deteccao IS NOT NULL";

        using var conn = _factory.Create();
        return await conn.QueryFirstOrDefaultAsync<DateOnly?>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RegistroHistoricoNotificacaoEmergencia>>
        ListarAsync(
            FiltroHistoricoNotificacoesEmergencia filtro,
            CancellationToken cancellationToken = default)
    {
        var f = filtro.Normalizado();

        // Cláusulas condicionais só quando o filtro vem preenchido —
        // nada de parâmetro nulo com cast no predicado.
        var condicoes = new List<string>();
        var parametros = new DynamicParameters();
        if (f.UsuarioId.HasValue)
        {
            condicoes.Add("n.usuario_id = @UsuarioId");
            parametros.Add("UsuarioId", f.UsuarioId.Value);
        }

        if (f.De.HasValue)
        {
            condicoes.Add("n.criado_em >= @De");
            parametros.Add("De", f.De.Value);
        }

        if (f.Ate.HasValue)
        {
            condicoes.Add("n.criado_em < @Ate");
            parametros.Add("Ate", f.Ate.Value);
        }

        if (f.DataUltimoCheckin.HasValue)
        {
            condicoes.Add("n.data_ultimo_checkin = @DataUltimoCheckin");
            parametros.Add("DataUltimoCheckin", f.DataUltimoCheckin.Value);
        }

        if (f.Estado is not null)
        {
            // Estado é da linha de estado do episódio: traz o episódio
            // inteiro (estado + tentativas), não só a linha de estado.
            condicoes.Add(@"
                EXISTS (
                    SELECT 1 FROM notificacoes_emergencia e
                     WHERE e.usuario_id = n.usuario_id
                       AND e.data_ultimo_checkin = n.data_ultimo_checkin
                       AND e.tipo = 'episodio'
                       AND e.status = @Estado)");
            parametros.Add("Estado", f.Estado);
        }

        parametros.Add("Limite", f.Limite);
        parametros.Add("Deslocamento", f.Deslocamento);

        var sql = @"
            SELECT n.usuario_id AS UsuarioId,
                   u.nome AS UsuarioNome,
                   n.data_ultimo_checkin AS DataUltimoCheckin,
                   n.tipo AS Tipo,
                   n.canal AS Canal,
                   n.tentativa AS Tentativa,
                   n.destino AS Destino,
                   n.status AS Status,
                   n.janela_expira_em AS JanelaExpiraEm,
                   n.proxima_tentativa_em AS ProximaTentativaEm,
                   n.provedor_id AS ProvedorId,
                   n.erro AS Erro,
                   n.criado_em AS CriadoEm,
                   n.atualizado_em AS AtualizadoEm
              FROM notificacoes_emergencia n
              JOIN usuarios u ON u.id = n.usuario_id"
            + (condicoes.Count > 0
                ? " WHERE " + string.Join(" AND ", condicoes)
                : string.Empty)
            + @"
             ORDER BY n.criado_em DESC,
                      n.data_ultimo_checkin DESC,
                      n.tipo, n.canal, n.tentativa
             LIMIT @Limite OFFSET @Deslocamento";

        using var conn = _factory.Create();
        var linhas = await conn.QueryAsync<LinhaHistorico>(
            new CommandDefinition(sql, parametros,
                cancellationToken: cancellationToken));

        // O destino integral não sai daqui: o histórico expõe só a
        // máscara (o dado completo já está no cadastro do contato).
        return linhas.Select(l => new RegistroHistoricoNotificacaoEmergencia
        {
            UsuarioId = l.UsuarioId,
            UsuarioNome = l.UsuarioNome,
            DataUltimoCheckin = l.DataUltimoCheckin,
            Tipo = l.Tipo,
            Canal = l.Canal,
            Tentativa = l.Tentativa,
            DestinoMascarado = MascaradorDestinoEmergencia.Mascarar(l.Destino),
            Status = l.Status,
            JanelaExpiraEm = l.JanelaExpiraEm,
            ProximaTentativaEm = l.ProximaTentativaEm,
            ProvedorId = l.ProvedorId,
            Erro = l.Erro,
            CriadoEm = l.CriadoEm,
            AtualizadoEm = l.AtualizadoEm,
        }).AsList();
    }

    // Linha crua da consulta do histórico (destino integral só até a
    // máscara). Classe com construtor sem parâmetros para o Dapper
    // materializar DATE/TIMESTAMPTZ, como o candidato da 7.5.
    private sealed class LinhaHistorico
    {
        public Guid UsuarioId { get; init; }
        public string UsuarioNome { get; init; } = string.Empty;
        public DateOnly DataUltimoCheckin { get; init; }
        public string Tipo { get; init; } = string.Empty;
        public string Canal { get; init; } = string.Empty;
        public int Tentativa { get; init; }
        public string? Destino { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset? JanelaExpiraEm { get; init; }
        public DateTimeOffset? ProximaTentativaEm { get; init; }
        public string? ProvedorId { get; init; }
        public string? Erro { get; init; }
        public DateTimeOffset CriadoEm { get; init; }
        public DateTimeOffset AtualizadoEm { get; init; }
    }

    /// <inheritdoc/>
    public async Task RegistrarDeteccaoAsync(
        DateOnly data,
        DateTimeOffset agora,
        CancellationToken cancellationToken = default)
    {
        const string sql = @"
            INSERT INTO notificacoes_emergencia_worker_estado
                (id, ultima_deteccao, atualizado_em)
            VALUES (1, @Data, @Agora)
            ON CONFLICT (id) DO UPDATE SET
                ultima_deteccao = EXCLUDED.ultima_deteccao,
                atualizado_em = EXCLUDED.atualizado_em";

        using var conn = _factory.Create();
        await conn.ExecuteAsync(new CommandDefinition(
            sql, new { Data = data, Agora = agora },
            cancellationToken: cancellationToken));
    }
}
