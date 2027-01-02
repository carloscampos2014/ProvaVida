using ProvaVida.Admin.Application.Queries;
using ProvaVida.Admin.Infrastructure;
using ProvaVida.Admin.Infrastructure.Queries;
using ProvaVida.Admin.Web.Components;
using ProvaVida.Admin.Web.Middleware;
using ProvaVida.Shared.Repositories;

var builder = WebApplication.CreateBuilder(args);

// ── Connection string ──────────────────────────────────────────────────────────
// Prioridade: env var DB_CONNECTION_STRING → appsettings ConnectionStrings:DefaultConnection
var connectionString =
    Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(connectionString))
{
    var startupLogger = LoggerFactory.Create(b => b.AddConsole()).CreateLogger("Startup");
    startupLogger.LogWarning(
        "Connection string não configurada. Defina a env var DB_CONNECTION_STRING ou " +
        "appsettings.json > ConnectionStrings:DefaultConnection. " +
        "A aplicação vai inicializar, mas queries de banco vão falhar.");
    connectionString = string.Empty;
}

// ── DI — infraestrutura de dados ──────────────────────────────────────────────
builder.Services.AddSingleton<IDbConnectionFactory>(
    _ => new AdminConnectionFactory(connectionString));

builder.Services.AddScoped<IAdminMetricasQueryService, AdminMetricasQueryService>();
builder.Services.AddScoped<IAdminUsuariosQueryService, AdminUsuariosQueryService>();
builder.Services.AddScoped<IAdminNotificacoesQueryService, AdminNotificacoesQueryService>();
builder.Services.AddScoped<IAdminCheckinsQueryService, AdminCheckinsQueryService>();

// Testes de envio (Fase 8, task 8.5): cliente do endpoint interno da API
// (PROVAVIDA_API_URL + segredo explícito ou derivado de ADMIN_SENHA)
// e leitura dos recentes.
// Sem configuração, o cliente devolve desativado nomeando o que falta.
var testeEnvioOptions = AdminTesteEnvioOptions.FromEnvironment();
builder.Services.AddSingleton(testeEnvioOptions);
builder.Services.AddScoped<IAdminTesteEnvioClient>(sp =>
    new AdminTesteEnvioClient(
        new HttpClient { Timeout = TimeSpan.FromSeconds(200) },
        sp.GetRequiredService<AdminTesteEnvioOptions>()));
builder.Services.AddScoped<IAdminTestesEnvioQueryService, AdminTestesEnvioQueryService>();

// Backup (Fase 8, task 8.6): estado da pasta + disparo manual com comando
// fixo. Singleton porque a trava de "um backup por vez" mora no serviço.
// Pasta/retenção por BACKUP_PASTA/BACKUP_RETENCAO, padrões do
// backup-original (/opt/provavida/backups, últimos 30).
var backupOptions = AdminBackupOptions.FromEnvironment();
builder.Services.AddSingleton(backupOptions);
builder.Services.AddSingleton<IAdminBackupService>(sp =>
    new AdminBackupService(
        sp.GetRequiredService<AdminBackupOptions>(),
        string.IsNullOrWhiteSpace(connectionString) ? null : connectionString,
        sp.GetRequiredService<IDbConnectionFactory>()));

// ── Blazor Server ──────────────────────────────────────────────────────────────
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ── Porta fixa 5019 (SSH tunnel — localhost only) ─────────────────────────────
builder.WebHost.UseUrls("http://localhost:5019");

var app = builder.Build();

// ── Pipeline HTTP ─────────────────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // Sem HSTS — app só é acessada via SSH tunnel (localhost)
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// Sem UseHttpsRedirection — acesso exclusivo via localhost / SSH tunnel

// Basic Auth protege todas as rotas (menos paths de infraestrutura Blazor)
app.UseMiddleware<BasicAuthMiddleware>();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
