using System.Diagnostics;
using System.Globalization;
using Dapper;
using Npgsql;
using ProvaVida.Admin.Application.Dtos;
using ProvaVida.Admin.Application.Queries;
using ProvaVida.Shared.Common;
using ProvaVida.Shared.Repositories;

namespace ProvaVida.Admin.Infrastructure.Queries;

/// <summary>
/// Configuração do backup (RF-806), por variável de ambiente. Os padrões
/// reaproveitam a regra da branch backup-original: pasta
/// /opt/provavida/backups, nome provavida-AAAAMMDD-HHMMSS.sql, retenção dos
/// últimos 30. Na linha atual não há job de backup (a API não tem Hangfire
/// nem BackupDatabaseJob) — o disparo é manual pela tela.
/// </summary>
public sealed record AdminBackupOptions(
    string Pasta,
    int Retencao,
    string PgDump)
{
    public const string PastaPadrao = "/opt/provavida/backups";
    public const int RetencaoPadrao = 30;

    public static AdminBackupOptions FromEnvironment()
    {
        var pasta = Environment.GetEnvironmentVariable("BACKUP_PASTA");
        var retencaoTexto =
            Environment.GetEnvironmentVariable("BACKUP_RETENCAO");
        var pgDump = Environment.GetEnvironmentVariable("BACKUP_PG_DUMP");

        var retencao = int.TryParse(
                retencaoTexto, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var valor)
            && valor > 0
                ? valor
                : RetencaoPadrao;

        return new AdminBackupOptions(
            string.IsNullOrWhiteSpace(pasta) ? PastaPadrao : pasta.Trim(),
            retencao,
            string.IsNullOrWhiteSpace(pgDump) ? "pg_dump" : pgDump.Trim());
    }
}

/// <summary>Desfecho bruto de uma execução do pg_dump (sem segredo).</summary>
public sealed record ResultadoExecucaoPgDump(
    bool Sucesso,
    string? Erro);

/// <summary>
/// Seam do processo pg_dump: em teste entra um fake que escreve o arquivo
/// (ou falha) sem tocar banco de verdade.
/// </summary>
public interface IExecutorPgDump
{
    Task<ResultadoExecucaoPgDump> ExecutarAsync(
        IReadOnlyList<string> argumentos,
        string? senha,
        CancellationToken cancellationToken);
}

/// <summary>
/// Executor real: processo filho com argumentos fixos montados pelo
/// servidor (ArgumentList, sem shell), senha só na variável PGPASSWORD do
/// processo filho, timeout com kill da árvore. stderr vira erro resumido,
/// sem a senha.
/// </summary>
public sealed class ExecutorPgDumpProcesso : IExecutorPgDump
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);
    private readonly string _pgDump;

    public ExecutorPgDumpProcesso(string pgDump) => _pgDump = pgDump;

    public async Task<ResultadoExecucaoPgDump> ExecutarAsync(
        IReadOnlyList<string> argumentos,
        string? senha,
        CancellationToken cancellationToken)
    {
        var inicio = new ProcessStartInfo
        {
            FileName = _pgDump,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        foreach (var argumento in argumentos)
            inicio.ArgumentList.Add(argumento);
        if (!string.IsNullOrEmpty(senha))
            inicio.Environment["PGPASSWORD"] = senha;

        Process? processo = null;
        try
        {
            processo = Process.Start(inicio)
                ?? throw new InvalidOperationException(
                    "pg_dump não iniciou.");
            using var limite = CancellationTokenSource
                .CreateLinkedTokenSource(cancellationToken);
            limite.CancelAfter(Timeout);

            var erroTask = processo.StandardError.ReadToEndAsync(
                limite.Token);
            _ = processo.StandardOutput.ReadToEndAsync(limite.Token);
            await processo.WaitForExitAsync(limite.Token);
            var erro = (await erroTask).Trim();

            return processo.ExitCode == 0
                ? new ResultadoExecucaoPgDump(true, null)
                : new ResultadoExecucaoPgDump(
                    false,
                    $"pg_dump saiu com código {processo.ExitCode}" +
                    (erro.Length == 0 ? "." : $": {Resumir(erro)}"));
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            Matar(processo);
            return new ResultadoExecucaoPgDump(
                false, "pg_dump excedeu o timeout de 10 minutos.");
        }
        catch (Exception ex)
        {
            Matar(processo);
            return new ResultadoExecucaoPgDump(
                false, $"pg_dump não executou: {ex.Message}");
        }
        finally
        {
            processo?.Dispose();
        }
    }

    private static void Matar(Process? processo)
    {
        try
        {
            if (processo is { HasExited: false })
                processo.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // Melhor esforço: o timeout já virou resultado falhou.
        }
    }

    private static string Resumir(string texto) =>
        texto.Length <= 500 ? texto : texto[..500];
}

/// <summary>
/// Controle de backup (RF-806): estado lido da pasta, disparo manual com
/// comando fixo e retenção, auditoria em backups_admin (V008) quando a
/// tabela existe. Escreve em arquivo parcial e só renomeia no sucesso —
/// falha não deixa backup pela metade com nome de válido.
/// </summary>
public sealed class AdminBackupService : IAdminBackupService
{
    private const string PadraoNome = "provavida-*.sql";
    private const string FormatoNome = "yyyyMMdd-HHmmss";
    private static readonly TimeZoneInfo FusoSaoPaulo =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private readonly AdminBackupOptions _options;
    private readonly string? _connectionString;
    private readonly IDbConnectionFactory? _factory;
    private readonly IExecutorPgDump _executor;
    private readonly TimeProvider _relogio;
    private readonly SemaphoreSlim _trava = new(1, 1);

    public AdminBackupService(
        AdminBackupOptions options,
        string? connectionString,
        IDbConnectionFactory? factory = null,
        IExecutorPgDump? executor = null,
        TimeProvider? relogio = null)
    {
        _options = options;
        _connectionString = connectionString;
        _factory = factory;
        _executor = executor ?? new ExecutorPgDumpProcesso(options.PgDump);
        _relogio = relogio ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<Result<EstadoBackupAdminDto>> ObterEstadoAsync()
    {
        try
        {
            var arquivos = ListarArquivos();
            return Result<EstadoBackupAdminDto>.Ok(
                new EstadoBackupAdminDto
                {
                    Pasta = _options.Pasta,
                    PastaExiste = Directory.Exists(_options.Pasta),
                    Retencao = _options.Retencao,
                    Quantidade = arquivos.Count,
                    TamanhoTotalBytes = arquivos.Sum(a => a.TamanhoBytes),
                    Ultimo = arquivos.FirstOrDefault(),
                    Recentes = arquivos.Take(10).ToList(),
                    JanelaGracaAberta = await JanelaGracaAbertaAsync(),
                });
        }
        catch (Exception ex)
        {
            return Result<EstadoBackupAdminDto>.Fail(ex.Message);
        }
    }

    /// <inheritdoc />
    public async Task<Result<ResultadoBackupAdminDto>> DispararAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await _trava.WaitAsync(0, cancellationToken))
        {
            return Result<ResultadoBackupAdminDto>.Ok(
                new ResultadoBackupAdminDto
                {
                    Status = "falhou",
                    Erro = "Já há um backup em andamento.",
                    CriadoEm = _relogio.GetUtcNow(),
                });
        }

        try
        {
            var resultado = await DispararInternoAsync(cancellationToken);
            await RegistrarAuditoriaAsync(resultado);
            return Result<ResultadoBackupAdminDto>.Ok(resultado);
        }
        finally
        {
            _trava.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BackupRecenteAdminDto>>>
        ListarRecentesAsync(int limite = 20)
    {
        try
        {
            if (_factory is null)
                return Result<IReadOnlyList<BackupRecenteAdminDto>>.Ok([]);

            using var conn = _factory.Create();
            var existe = await conn.ExecuteScalarAsync<string?>(
                "SELECT to_regclass('public.backups_admin')::text");
            if (existe is null)
                return Result<IReadOnlyList<BackupRecenteAdminDto>>.Ok([]);

            var linhas = await conn.QueryAsync<LinhaBackup>(
                """
                SELECT status AS Status,
                       arquivo AS Arquivo,
                       tamanho_bytes AS TamanhoBytes,
                       duracao_ms AS DuracaoMs,
                       erro AS Erro,
                       criado_em AS CriadoEm
                FROM backups_admin
                ORDER BY criado_em DESC, id DESC
                LIMIT @limite
                """,
                new { limite = Math.Clamp(limite, 1, 100) });

            return Result<IReadOnlyList<BackupRecenteAdminDto>>.Ok(
                linhas.Select(l => new BackupRecenteAdminDto
                {
                    Status = l.Status,
                    Arquivo = l.Arquivo,
                    TamanhoBytes = l.TamanhoBytes,
                    DuracaoMs = l.DuracaoMs,
                    Erro = l.Erro,
                    CriadoEm = ParaOffset(l.CriadoEm),
                }).ToList());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<BackupRecenteAdminDto>>
                .Fail(ex.Message);
        }
    }

    /// <summary>Nome do arquivo no padrão do backup-original.</summary>
    public static string NomeArquivo(DateTimeOffset agora)
    {
        var local = TimeZoneInfo.ConvertTime(agora, FusoSaoPaulo);
        return "provavida-" +
            local.ToString(FormatoNome, CultureInfo.InvariantCulture) +
            ".sql";
    }

    /// <summary>
    /// Argumentos fixos do pg_dump (formato plain, como o backup-original):
    /// só valores da connection string e o caminho gerado pelo servidor —
    /// nada vem da tela. A senha nunca entra aqui, vai em PGPASSWORD.
    /// </summary>
    public static IReadOnlyList<string> MontarArgumentos(
        NpgsqlConnectionStringBuilder conexao,
        string caminhoArquivo) =>
    [
        "-h", conexao.Host ?? "localhost",
        "-p", conexao.Port.ToString(CultureInfo.InvariantCulture),
        "-U", conexao.Username ?? string.Empty,
        "-d", conexao.Database ?? string.Empty,
        "-f", caminhoArquivo,
    ];

    private async Task<ResultadoBackupAdminDto> DispararInternoAsync(
        CancellationToken cancellationToken)
    {
        var inicio = _relogio.GetUtcNow();
        var cronometro = Stopwatch.StartNew();

        ResultadoBackupAdminDto Desfecho(
            string status, string? arquivo, long? tamanho, string? erro) =>
            new()
            {
                Status = status,
                Arquivo = arquivo,
                TamanhoBytes = tamanho,
                DuracaoMs = cronometro.ElapsedMilliseconds,
                Erro = erro,
                CriadoEm = inicio,
            };

        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return Desfecho(
                "desativado", null, null,
                "Backup desativado: DB_CONNECTION_STRING não configurada.");
        }

        NpgsqlConnectionStringBuilder conexao;
        try
        {
            conexao = new NpgsqlConnectionStringBuilder(_connectionString);
        }
        catch (Exception)
        {
            return Desfecho(
                "desativado", null, null,
                "Backup desativado: DB_CONNECTION_STRING inválida.");
        }

        if (string.IsNullOrWhiteSpace(conexao.Database) ||
            string.IsNullOrWhiteSpace(conexao.Username))
        {
            return Desfecho(
                "desativado", null, null,
                "Backup desativado: DB_CONNECTION_STRING sem banco/usuário.");
        }

        string nome;
        string caminhoFinal;
        string caminhoParcial;
        try
        {
            Directory.CreateDirectory(_options.Pasta);
            nome = NomeArquivo(inicio);
            caminhoFinal = Path.Combine(_options.Pasta, nome);
            caminhoParcial = caminhoFinal + ".parcial";
        }
        catch (Exception ex)
        {
            return Desfecho(
                "falhou", null, null,
                $"Não foi possível preparar a pasta de backup: {ex.Message}");
        }

        var execucao = await _executor.ExecutarAsync(
            MontarArgumentos(conexao, caminhoParcial),
            conexao.Password,
            cancellationToken);

        if (!execucao.Sucesso || !File.Exists(caminhoParcial))
        {
            ApagarSeExistir(caminhoParcial);
            return Desfecho(
                "falhou", null, null,
                execucao.Erro ?? "pg_dump não gerou o arquivo.");
        }

        try
        {
            File.Move(caminhoParcial, caminhoFinal, overwrite: true);
            var tamanho = new FileInfo(caminhoFinal).Length;
            AplicarRetencao();
            return Desfecho("sucesso", nome, tamanho, null);
        }
        catch (Exception ex)
        {
            ApagarSeExistir(caminhoParcial);
            return Desfecho(
                "falhou", null, null,
                $"Backup gerado mas não finalizado: {ex.Message}");
        }
    }

    private List<ArquivoBackupAdminDto> ListarArquivos()
    {
        if (!Directory.Exists(_options.Pasta))
            return [];

        return Directory
            .EnumerateFiles(_options.Pasta, PadraoNome)
            .Select(caminho => new FileInfo(caminho))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f => new ArquivoBackupAdminDto
            {
                Nome = f.Name,
                Caminho = f.FullName,
                TamanhoBytes = f.Length,
                CriadoEm = QuandoDoNome(f.Name) ??
                    new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero),
            })
            .ToList();
    }

    /// <summary>Retenção do backup-original: ficam os últimos N.</summary>
    private void AplicarRetencao()
    {
        var antigos = ListarArquivos().Skip(_options.Retencao);
        foreach (var antigo in antigos)
            ApagarSeExistir(antigo.Caminho);
    }

    private static DateTimeOffset? QuandoDoNome(string nome)
    {
        // provavida-AAAAMMDD-HHMMSS.sql, hora America/Sao_Paulo.
        var miolo = nome
            .Replace("provavida-", string.Empty, StringComparison.Ordinal)
            .Replace(".sql", string.Empty, StringComparison.Ordinal);
        if (!DateTime.TryParseExact(
                miolo, FormatoNome, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local))
            return null;

        var deslocamento = FusoSaoPaulo.GetUtcOffset(local);
        return new DateTimeOffset(local, deslocamento);
    }

    private async Task<bool?> JanelaGracaAbertaAsync()
    {
        try
        {
            if (_factory is null)
                return null;

            using var conn = _factory.Create();
            var existe = await conn.ExecuteScalarAsync<string?>(
                "SELECT to_regclass('public.notificacoes_emergencia')::text");
            if (existe is null)
                return null;

            var abertas = await conn.ExecuteScalarAsync<long>(
                """
                SELECT COUNT(*) FROM notificacoes_emergencia
                WHERE tipo = 'episodio' AND status = 'aguardando_resposta'
                """);
            return abertas > 0;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task RegistrarAuditoriaAsync(
        ResultadoBackupAdminDto resultado)
    {
        try
        {
            if (_factory is null)
                return;

            using var conn = _factory.Create();
            var existe = await conn.ExecuteScalarAsync<string?>(
                "SELECT to_regclass('public.backups_admin')::text");
            if (existe is null)
                return;

            await conn.ExecuteAsync(
                """
                INSERT INTO backups_admin
                    (status, arquivo, tamanho_bytes, duracao_ms, erro)
                VALUES
                    (@Status, @Arquivo, @TamanhoBytes, @DuracaoMs, @Erro)
                """,
                new
                {
                    resultado.Status,
                    resultado.Arquivo,
                    resultado.TamanhoBytes,
                    resultado.DuracaoMs,
                    resultado.Erro,
                });
        }
        catch (Exception)
        {
            // Auditoria não derruba o disparo já feito; a tela mostra o
            // resultado e o estado da pasta continua sendo a verdade.
        }
    }

    private static void ApagarSeExistir(string caminho)
    {
        try
        {
            if (File.Exists(caminho))
                File.Delete(caminho);
        }
        catch (Exception)
        {
            // Melhor esforço: parcial esquecido não entra no estado
            // (padrão provavida-*.sql não casa .parcial).
        }
    }

    private static DateTimeOffset ParaOffset(DateTime valor) =>
        new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));

    private sealed class LinhaBackup
    {
        public string Status { get; init; } = string.Empty;
        public string? Arquivo { get; init; }
        public long? TamanhoBytes { get; init; }
        public long? DuracaoMs { get; init; }
        public string? Erro { get; init; }
        public DateTime CriadoEm { get; init; }
    }
}
