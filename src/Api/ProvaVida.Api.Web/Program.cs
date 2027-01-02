using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using ProvaVida.Api.Application.NotificacoesEmergencia;
using ProvaVida.Api.Application.Services;
using ProvaVida.Api.Web.Controllers;
using ProvaVida.Api.Domain.Interfaces;
using ProvaVida.Api.Infrastructure;
using ProvaVida.Api.Infrastructure.Data;
using ProvaVida.Api.Infrastructure.NotificacoesEmergencia;
using ProvaVida.Api.Infrastructure.Repositories;
using ProvaVida.Api.Infrastructure.Services;
using ProvaVida.Shared.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Connection string: env var tem precedência sobre appsettings
var connectionString =
    Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Connection string não configurada. " +
        "Defina a variável de ambiente 'DB_CONNECTION_STRING' ou 'ConnectionStrings:DefaultConnection' no appsettings.");

// IDbConnectionFactory como Singleton (stateless, só guarda a connection string)
builder.Services.AddSingleton<IDbConnectionFactory>(_ => new PostgresConnectionFactory(connectionString));

// Repositórios
builder.Services.AddScoped<IUsuarioRepository, PostgresUsuarioRepository>();
builder.Services.AddScoped<ICheckinRepository, PostgresCheckinRepository>();
builder.Services.AddScoped<IRefreshTokenRepository, PostgresRefreshTokenRepository>();
builder.Services.AddScoped<IHeartbeatRepository, PostgresHeartbeatRepository>();

// Serviços de autenticação
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthApplicationService, AuthApplicationService>();

// Serviços de conta
builder.Services.AddScoped<IAlterarContaCommandService, AlterarContaCommandService>();
builder.Services.AddScoped<IExcluirContaCommandService, ExcluirContaCommandService>();

// Serviços de check-in
builder.Services.AddScoped<ICheckinCommandService, CheckinCommandService>();

// Serviços de heartbeat
builder.Services.AddScoped<IHeartbeatCommandService, HeartbeatCommandService>();

// Canal de e-mail de emergência (Fase 7, task 7.1): Gmail SMTP quando EMAIL_*
// está configurado; sem credencial, canal desativado sem derrubar a API (RF-708.2)
var emailOptions = EmailEmergenciaOptions.FromEnvironment(out var emailFaltantes);
if (emailOptions is not null)
{
    builder.Services.AddSingleton<IEmailEmergenciaService>(sp =>
        new GmailSmtpEmailEmergenciaService(
            emailOptions,
            new SmtpTransporteEmail(emailOptions),
            sp.GetRequiredService<ILogger<GmailSmtpEmailEmergenciaService>>()));
}
else
{
    builder.Services.AddSingleton<IEmailEmergenciaService>(sp =>
        new EmailEmergenciaDesativadoService(
            sp.GetRequiredService<ILogger<EmailEmergenciaDesativadoService>>(),
            emailFaltantes));
    // Só os nomes das variáveis faltantes, nunca valores
    Console.WriteLine(
        "Canal de e-mail de emergência desativado: faltam " +
        string.Join(", ", emailFaltantes) + ".");
}

// Canal de WhatsApp de emergência (Fase 7, task 7.2): Twilio quando TWILIO_*
// está configurado (template aprovado é opcional: sem ele, texto livre
// como na backup-original); sem credencial/remetente, canal
// desativado sem derrubar a API (RF-708.2)
var whatsAppOptions = WhatsAppEmergenciaOptions.FromEnvironment(out var whatsAppFaltantes);
if (whatsAppOptions is not null)
{
    builder.Services.AddSingleton<IWhatsAppEmergenciaService>(sp =>
        new TwilioWhatsAppEmergenciaService(
            whatsAppOptions,
            new TwilioTransporteWhatsApp(
                whatsAppOptions,
                new HttpClient { Timeout = Timeout.InfiniteTimeSpan }),
            sp.GetRequiredService<ILogger<TwilioWhatsAppEmergenciaService>>()));
}
else
{
    builder.Services.AddSingleton<IWhatsAppEmergenciaService>(sp =>
        new WhatsAppEmergenciaDesativadoService(
            sp.GetRequiredService<ILogger<WhatsAppEmergenciaDesativadoService>>(),
            whatsAppFaltantes));
    // Só os nomes das variáveis faltantes, nunca valores
    Console.WriteLine(
        "Canal de WhatsApp de emergência desativado: faltam " +
        string.Join(", ", whatsAppFaltantes) + ".");
}

// Canal de SMS de emergência (Fase 7, task 7.3): Twilio quando TWILIO_*
// (credencial + remetente) está configurado; sem isso, canal desativado
// sem derrubar a API (RF-708.2)
var smsOptions = SmsEmergenciaOptions.FromEnvironment(out var smsFaltantes);
if (smsOptions is not null)
{
    builder.Services.AddSingleton<ISmsEmergenciaService>(sp =>
        new TwilioSmsEmergenciaService(
            smsOptions,
            new TwilioTransporteSms(
                smsOptions,
                new HttpClient { Timeout = Timeout.InfiniteTimeSpan }),
            sp.GetRequiredService<ILogger<TwilioSmsEmergenciaService>>()));
}
else
{
    builder.Services.AddSingleton<ISmsEmergenciaService>(sp =>
        new SmsEmergenciaDesativadoService(
            sp.GetRequiredService<ILogger<SmsEmergenciaDesativadoService>>(),
            smsFaltantes));
    // Só os nomes das variáveis faltantes, nunca valores
    Console.WriteLine(
        "Canal de SMS de emergência desativado: faltam " +
        string.Join(", ", smsFaltantes) + ".");
}

// Canal de ligação de emergência (Fase 7, task 7.4): Twilio voz, só
// fallback quando e-mail + WhatsApp + SMS falham os três (RF-703.2);
// sem TWILIO_* completo, canal desativado sem derrubar a API (RF-708.2)
var ligacaoOptions = LigacaoEmergenciaOptions.FromEnvironment(out var ligacaoFaltantes);
if (ligacaoOptions is not null)
{
    builder.Services.AddSingleton<ILigacaoEmergenciaService>(sp =>
        new TwilioLigacaoEmergenciaService(
            ligacaoOptions,
            new TwilioTransporteLigacao(
                ligacaoOptions,
                new HttpClient { Timeout = Timeout.InfiniteTimeSpan }),
            sp.GetRequiredService<ILogger<TwilioLigacaoEmergenciaService>>()));
}
else
{
    builder.Services.AddSingleton<ILigacaoEmergenciaService>(sp =>
        new LigacaoEmergenciaDesativadoService(
            sp.GetRequiredService<ILogger<LigacaoEmergenciaDesativadoService>>(),
            ligacaoFaltantes));
    // Só os nomes das variáveis faltantes, nunca valores
    Console.WriteLine(
        "Canal de ligação de emergência desativado: faltam " +
        string.Join(", ", ligacaoFaltantes) + ".");
}

// Worker de episódios de emergência (Fase 7, task 7.5): máquina de
// estados do backup-original sobre os canais 7.1-7.4; com todos os
// canais desativados sobe sem enviar nada (RF-708.2)
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IEpisodiosEmergenciaRepository, PostgresEpisodiosEmergenciaRepository>();
// Histórico consultável (task 7.6): mesma tabela, só leitura — base
// do dashboard da Fase 8; sem endpoint nesta task
builder.Services.AddScoped<IHistoricoNotificacoesEmergenciaRepository, PostgresEpisodiosEmergenciaRepository>();
builder.Services.AddScoped<IEpisodiosEmergenciaService, EpisodiosEmergenciaService>();
builder.Services.AddSingleton<RetornoEmergenciaTrigger>();
builder.Services.AddHostedService<NotificacaoMulticanalEmergenciaWorker>();

// Teste de envio do Admin (Fase 8, task 8.5): endpoint interno protegido
// por segredo compartilhado (ADMIN_TESTE_ENVIO_SEGREDO explícito ou
// derivado de ADMIN_SENHA); sem nenhum dos dois, a
// rota responde 404. Serviço singleton por causa da trava contra disparo
// repetido em memória; repositório stateless também singleton.
var testeEnvioOptions = TesteEnvioInternoOptions.FromEnvironment();
builder.Services.AddSingleton(testeEnvioOptions);
if (testeEnvioOptions.Segredo is null)
{
    // Só o nome da variável, nunca valor
    Console.WriteLine(
        "Endpoint interno de teste de envio fechado: faltam " +
        TesteEnvioInternoOptions.VariavelSegredo + " e ADMIN_SENHA.");
}
builder.Services.AddSingleton<ITestesEnvioRepository, PostgresTestesEnvioRepository>();
builder.Services.AddSingleton<ITesteEnvioService, TesteEnvioService>();

// JWT Bearer — lê de env var com fallback para Jwt:Secret na configuração
var jwtSecret =
    Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException(
        "Segredo JWT não configurado. " +
        "Defina a variável de ambiente 'JWT_SECRET' ou 'Jwt:Secret' no appsettings.");

// Fix: propaga o segredo JWT para Jwt:Secret para que JwtTokenService o encontre
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Jwt:Secret"] = jwtSecret
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateIssuer = false,
            ValidateAudience = false
        };
    });

builder.Services.AddAuthorization();

// Controllers
builder.Services.AddControllers();

// OpenAPI + Scalar
builder.Services.AddOpenApi();

var app = builder.Build();

// DbUp migrations — executadas antes de aceitar requests
var migrationLogger = app.Services.GetRequiredService<ILogger<DatabaseMigrator>>();
var migrator = new DatabaseMigrator(connectionString, migrationLogger);
migrator.Migrate();

// Scalar UI
app.MapScalarApiReference(options =>
{
    options.WithTitle("ProvaVida API");
});
app.MapOpenApi();

// Em desenvolvimento o app usa HTTP; o redirect para HTTPS descarta o header Authorization (401).
if (!app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// Necessário para WebApplicationFactory nos testes de integração
public partial class Program { }
