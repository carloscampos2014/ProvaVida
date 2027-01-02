using FluentAssertions;
using Npgsql;
using ProvaVida.Admin.Infrastructure.Queries;

namespace ProvaVida.Admin.Tests.Queries;

/// <summary>
/// Unitários da 8.6 (RF-806): estado da pasta, nome/argumentos fixos,
/// disparo com executor fake (sucesso, falha sem parcial, desativado sem
/// connection string) e retenção. Nenhum pg_dump de verdade.
/// </summary>
public class AdminBackup86Tests : IDisposable
{
    private const string Conexao =
        "Host=db.local;Port=5433;Database=provavida;" +
        "Username=provavida;Password=segredo-de-teste";

    private readonly string _pasta = Path.Combine(
        Path.GetTempPath(), "provavida-backup-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, recursive: true);
    }

    private sealed class ExecutorFake : IExecutorPgDump
    {
        public bool Sucesso { get; set; } = true;
        public string Conteudo { get; set; } = "-- dump de teste";
        public IReadOnlyList<string>? UltimosArgumentos { get; private set; }
        public string? UltimaSenha { get; private set; }

        public async Task<ResultadoExecucaoPgDump> ExecutarAsync(
            IReadOnlyList<string> argumentos,
            string? senha,
            CancellationToken cancellationToken)
        {
            UltimosArgumentos = argumentos;
            UltimaSenha = senha;
            var destino = argumentos[^1];
            await File.WriteAllTextAsync(destino, Conteudo, cancellationToken);
            return Sucesso
                ? new ResultadoExecucaoPgDump(true, null)
                : new ResultadoExecucaoPgDump(false, "pg_dump falhou (fake).");
        }
    }

    private AdminBackupService Servico(
        ExecutorFake executor,
        string? conexao = Conexao,
        int retencao = 30) =>
        new(
            new AdminBackupOptions(_pasta, retencao, "pg_dump"),
            conexao,
            factory: null,
            executor: executor,
            relogio: new RelogioFixo());

    private sealed class RelogioFixo : TimeProvider
    {
        // 2027-01-01 20:55 em São Paulo (23:55 UTC, horário do job antigo).
        public override DateTimeOffset GetUtcNow() =>
            new(2027, 1, 1, 23, 55, 0, TimeSpan.Zero);
    }

    [Fact]
    public void NomeArquivo_PadraoBackupOriginalHoraSaoPaulo()
    {
        AdminBackupService.NomeArquivo(
                new DateTimeOffset(2027, 1, 1, 23, 55, 0, TimeSpan.Zero))
            .Should().Be("provavida-20270101-205500.sql");
    }

    [Fact]
    public void MontarArgumentos_FixosSemSenha()
    {
        var argumentos = AdminBackupService.MontarArgumentos(
            new NpgsqlConnectionStringBuilder(Conexao),
            "/opt/provavida/backups/provavida-20270101-205500.sql.parcial");

        argumentos.Should().Equal(
            "-h", "db.local",
            "-p", "5433",
            "-U", "provavida",
            "-d", "provavida",
            "-f", "/opt/provavida/backups/provavida-20270101-205500.sql.parcial");
        argumentos.Should().NotContain(a => a.Contains("segredo"));
    }

    [Fact]
    public async Task Estado_PastaInexistente_DeclaraSemFingir()
    {
        var resultado = await Servico(new ExecutorFake()).ObterEstadoAsync();

        resultado.Success.Should().BeTrue(resultado.MessageErro);
        resultado.Data!.PastaExiste.Should().BeFalse();
        resultado.Data.Quantidade.Should().Be(0);
        resultado.Data.Ultimo.Should().BeNull();
        resultado.Data.Retencao.Should().Be(30);
    }

    [Fact]
    public async Task Estado_ComBackups_UltimoQuantidadeETamanho()
    {
        Directory.CreateDirectory(_pasta);
        await File.WriteAllTextAsync(
            Path.Combine(_pasta, "provavida-20261230-205500.sql"), "12345");
        await File.WriteAllTextAsync(
            Path.Combine(_pasta, "provavida-20270101-205500.sql"), "1234567");
        await File.WriteAllTextAsync(
            Path.Combine(_pasta, "outro.sql"), "ignorado");
        await File.WriteAllTextAsync(
            Path.Combine(_pasta, "provavida-20270101-210000.sql.parcial"),
            "parcial ignorado");

        var resultado = await Servico(new ExecutorFake()).ObterEstadoAsync();

        resultado.Success.Should().BeTrue(resultado.MessageErro);
        resultado.Data!.Quantidade.Should().Be(2);
        resultado.Data.TamanhoTotalBytes.Should().Be(12);
        resultado.Data.Ultimo!.Nome
            .Should().Be("provavida-20270101-205500.sql");
        resultado.Data.Ultimo.TamanhoBytes.Should().Be(7);
        resultado.Data.Ultimo.CriadoEm
            .Should().Be(new DateTimeOffset(
                2027, 1, 1, 20, 55, 0, TimeSpan.FromHours(-3)));
    }

    [Fact]
    public async Task Disparar_Sucesso_GeraArquivoSenhaForaDosArgumentos()
    {
        var executor = new ExecutorFake();

        var resultado = await Servico(executor).DispararAsync();

        resultado.Success.Should().BeTrue(resultado.MessageErro);
        resultado.Data!.Status.Should().Be("sucesso");
        resultado.Data.Arquivo.Should().Be("provavida-20270101-205500.sql");
        File.Exists(Path.Combine(_pasta, resultado.Data.Arquivo!))
            .Should().BeTrue();
        Directory.EnumerateFiles(_pasta, "*.parcial").Should().BeEmpty();
        executor.UltimaSenha.Should().Be("segredo-de-teste");
        executor.UltimosArgumentos.Should()
            .NotContain(a => a.Contains("segredo"));
    }

    [Fact]
    public async Task Disparar_FalhaDoPgDump_NaoDeixaParcialNemFinal()
    {
        var executor = new ExecutorFake { Sucesso = false };

        var resultado = await Servico(executor).DispararAsync();

        resultado.Data!.Status.Should().Be("falhou");
        resultado.Data.Erro.Should().Contain("fake");
        Directory.EnumerateFiles(_pasta).Should().BeEmpty();
    }

    [Fact]
    public async Task Disparar_SemConnectionString_DesativadoNomeandoVariavel()
    {
        var executor = new ExecutorFake();

        var resultado = await Servico(executor, conexao: null)
            .DispararAsync();

        resultado.Data!.Status.Should().Be("desativado");
        resultado.Data.Erro.Should().Contain("DB_CONNECTION_STRING");
        executor.UltimosArgumentos.Should().BeNull();
    }

    [Fact]
    public async Task Disparar_RetencaoMantemUltimosN()
    {
        Directory.CreateDirectory(_pasta);
        for (var dia = 1; dia <= 5; dia++)
        {
            await File.WriteAllTextAsync(
                Path.Combine(
                    _pasta, $"provavida-202612{dia:00}-205500.sql"),
                "x");
        }

        var resultado = await Servico(new ExecutorFake(), retencao: 3)
            .DispararAsync();

        resultado.Data!.Status.Should().Be("sucesso");
        var restantes = Directory.EnumerateFiles(_pasta, "provavida-*.sql")
            .Select(Path.GetFileName)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        restantes.Should().Equal(
            "provavida-20261204-205500.sql",
            "provavida-20261205-205500.sql",
            "provavida-20270101-205500.sql");
    }
}
