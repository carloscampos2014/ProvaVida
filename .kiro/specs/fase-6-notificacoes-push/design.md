# Design Document

> **Status: RASCUNHO para revisão (2026-12-30).** Decisões em aberto estão marcadas
> **DECISÃO PENDENTE** em `requirements.md`; este design assume as recomendações
> (FCM, só Android, fuso `America/Sao_Paulo`, janela de recuperação, vários tokens
> por usuário, heartbeat não substitui check-in) e indica onde cada decisão muda o desenho.

## Overview

A Fase 6 adiciona push do servidor para o celular seguindo Clean Architecture:
o app registra o device token via endpoint autenticado; dois workers agendados na
API selecionam usuários elegíveis (sem check-in) e enviam via uma abstração
`IPushNotificationService`, cuja implementação fala com o FCM. Um registro de
envios garante idempotência (um push de cada tipo por usuário por dia).

É a primeira vez que a API ganha workers: hoje só o mobile tem
`BackgroundService` (`SyncWorker`, `HeartbeatWorker`), e o padrão deles
(scope por ciclo, log, nunca derrubar o host) é o modelo aqui.

## Architecture

```
Mobile.App (MAUI/Android)
  Permissão POST_NOTIFICATIONS (Android 13+) + obtenção do token FCM
      ↓
Mobile.Application
  IPushTokenMobileService  ← registra/remove token via IApiClient (JWT via TokenManager)
      ↓ HTTPS + JWT
Api.Web
  DeviceTokenController: PUT /device-token · DELETE /device-token
      ↓
Api.Application
  IDeviceTokenCommandService · INotificacaoPushService (elegibilidade + envio)
  IPushNotificationService   ← interface aqui (abstração do provedor)
  IDeviceTokenRepository · INotificacaoEnviadaRepository  ← interfaces
      ↓
Api.Infrastructure
  PostgresDeviceTokenRepository · PostgresNotificacaoEnviadaRepository (Dapper)
  FcmPushNotificationService (FirebaseAdmin SDK)  ← só a implementação
  Workers: NotificacaoPushUsuarioWorker · NotificacaoPushEmergenciaWorker
      ↓
PostgreSQL: device_tokens · notificacoes_enviadas
```

Regras de dependência (as mesmas das fases anteriores):

- Interfaces em `Api.Application`; implementações em `Api.Infrastructure`.
- Workers em `Api.Infrastructure/Workers/` (arquitetura §3/§9 já prevê esse lugar),
  registrados como `AddHostedService` no `Program.cs` da API.
- Worker é singleton: cria `IServiceScope` por ciclo para resolver serviços scoped,
  igual aos workers mobile.
- Elegibilidade é regra de aplicação testável sem relógio real nem FCM:
  `INotificacaoPushService` recebe a data de referência como parâmetro; o worker
  só decide **quando** chamar.

### Fluxo de envio (20h e D+2)

```
Worker acorda (horário agendado ou janela de recuperação)
  → cria scope, resolve INotificacaoPushService
  → elegíveis = usuários sem check-in no(s) dia(s) da regra, com device token,
                e sem registro de envio do tipo no dia
  → para cada usuário:
      → envia para cada token via IPushNotificationService
      → token inválido → apaga o token (RF-604.1); erro transitório → log
      → pelo menos um sucesso → grava notificacoes_enviadas (idempotência)
  → log do ciclo: elegíveis, enviados, falhas, tokens removidos
```

## Components and Interfaces

### `IPushNotificationService` — `Api.Application/Notificacoes/`

Abstração do provedor; troca de provedor (ou entrada do iOS) não toca nos workers.

```csharp
public interface IPushNotificationService
{
    /// <summary>Envia um push para um device token.</summary>
    Task<PushEnvioResult> EnviarAsync(string deviceToken, string titulo, string corpo);
}
```

`PushEnvioResult` distingue três desfechos, porque o tratamento difere:
`Sucesso`, `TokenInvalido` (apagar token) e `FalhaTransitoria` (manter e logar).
Implementação: `FcmPushNotificationService` em `Api.Infrastructure/Notificacoes/`
com o SDK `FirebaseAdmin`, inicializado a partir da credencial em variável de
ambiente (ver Configuração). Sem credencial, registra-se uma implementação
desativada que loga e retorna `FalhaTransitoria` — a API sobe igual (RF-606.1).

### Endpoints de device token — `Api.Web/Controllers/DeviceTokenController.cs`

| Método | Rota | Corpo | Efeito |
|---|---|---|---|
| PUT | `/device-token` | `{ token, plataforma }` | Upsert do token para o usuário do JWT (RF-601.1–601.4) |
| DELETE | `/device-token` | `{ token }` | Remove o token se pertencer ao usuário do JWT (logoff, RF-601.5) |

- Autenticado (JWT); o `usuario_id` vem **sempre** do token, nunca do corpo —
  mesmo padrão do `AccountController` (claim `NameIdentifier`).
- DTOs no `Shared`: `RegistrarDeviceTokenRequest`, `RemoverDeviceTokenRequest`.
- Validação com FluentValidation (token obrigatório, tamanho máximo; plataforma
  em lista conhecida — `android` nesta fase, DECISÃO PENDENTE 2).
- Upsert por `token` único: `INSERT ... ON CONFLICT (token) DO UPDATE SET
  usuario_id = EXCLUDED.usuario_id, atualizado_em = NOW()` — cobre registro novo,
  re-registro e troca de conta no mesmo aparelho (RF-601.3/601.4).

### Workers agendados — `Api.Infrastructure/Workers/`

- `NotificacaoPushUsuarioWorker`: disparo diário às 20h.
- `NotificacaoPushEmergenciaWorker`: disparo diário às 21h (regra D+2).
- Agendamento sem biblioteca nova (KISS): `BackgroundService` que calcula o
  próximo horário no fuso de referência (DECISÃO PENDENTE 3), dorme até lá com
  `Task.Delay`, executa o ciclo e repete. Relógio abstraído (`TimeProvider` do
  .NET) para teste do cálculo de próximo disparo.
- **Janela de recuperação** (se aprovada): na subida e a cada verificação
  periódica curta (ex.: a cada 15 min dentro do mesmo worker), se o horário do
  dia já passou, ainda é o mesmo dia no fuso de referência e há elegíveis sem
  registro de envio, executa o ciclo. A idempotência (RF-605) torna a
  verificação repetida segura.
- Exceção num ciclo nunca derruba a API: log de erro e próximo ciclo normal,
  mesmo espírito dos workers mobile.
- Horários e fuso via configuração (`Push:HorarioUsuario`, `Push:HorarioEmergencia`,
  `Push:FusoHorario`) com padrões 20:00, 21:00 e `America/Sao_Paulo` — mudar o
  horário não exige recompilar.

### Elegibilidade — `Api.Application/Notificacoes/NotificacaoPushService.cs`

Consultas Dapper explícitas (sem ORM), uma por regra:

- **20h:** usuários sem linha em `checkins` com `data = @hoje`, com pelo menos um
  `device_tokens`, e sem `notificacoes_enviadas` do tipo `push_usuario` em `@hoje`.
- **D+2 21h:** idem, exigindo ausência de check-in em `@hoje` **e** `@ontem`,
  tipo `push_emergencia`.
- `@hoje` é a data no fuso de referência no instante do ciclo. Limite conhecido
  (DECISÃO PENDENTE 3): a `data` do check-in é a data local do aparelho; para
  usuários no Brasil os dois coincidem.
- Heartbeat **não** entra na elegibilidade (DECISÃO PENDENTE 6).

### Mobile — registro do token

- `IPushTokenMobileService` em `Mobile.Application`: obtém o token da plataforma,
  registra no login/abertura logada e remove no logoff (antes de limpar a sessão).
  Falha de registro **nunca** bloqueia login nem uso do app — log e tenta de novo
  na próxima abertura.
- Android: pacote de integração FCM para MAUI (a confirmar na task 6.2 conforme
  compatibilidade com .NET 10), `google-services.json` no projeto Android,
  permissão `POST_NOTIFICATIONS` no `AndroidManifest.xml` e pedido de permissão
  em runtime (Android 13+). Negar a permissão não quebra nada (RF-601.7).
- Toque no push abre o app na tela de Check-in (deep link simples; sem tela nova).

## Data Models

### Migration API — `V006__criar_tabelas_push.sql` (próxima livre após V005)

```sql
CREATE TABLE IF NOT EXISTS device_tokens (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    token VARCHAR(512) NOT NULL UNIQUE,
    plataforma VARCHAR(20) NOT NULL,
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    atualizado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_device_tokens_usuario ON device_tokens (usuario_id);

CREATE TABLE IF NOT EXISTS notificacoes_enviadas (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    tipo VARCHAR(30) NOT NULL,          -- 'push_usuario' | 'push_emergencia'
    data_referencia DATE NOT NULL,      -- dia da regra no fuso de referência
    enviado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_notificacao_usuario_tipo_data
        UNIQUE (usuario_id, tipo, data_referencia)
);
```

- Vários tokens por usuário (DECISÃO PENDENTE 5): `token` único, `usuario_id`
  repetível. Se a decisão for um token só, basta `UNIQUE (usuario_id)` e o upsert
  muda de chave — o resto do design não muda.
- A unicidade `(usuario_id, tipo, data_referencia)` é a trava de idempotência no
  banco, além da consulta de elegibilidade: mesmo com dois ciclos simultâneos, o
  segundo registro falha e o envio não se repete.
- `notificacoes_enviadas` também é o histórico que a Fase 8 (dashboard de
  notificações) vai ler; a Fase 7 pode reutilizar a tabela com tipos próprios.
- Sem migration mobile: o token vive no provedor/plataforma, não no SQLite.

### Entidades

`DeviceToken` e `NotificacaoEnviada` como POCOs puros (padrão do projeto), em
`Api.Domain` (só a API usa; não espelhar no mobile sem necessidade).

## Configuração e segredos

Seguindo o padrão de `docs/Arquitetura.md` §10 (secrets fora do repo, env na VM):

| Variável | Uso |
|---|---|
| `FCM_CREDENTIALS_JSON` (ou caminho do arquivo) | Credencial da service account do Firebase para a API enviar |
| `Push:HorarioUsuario` / `Push:HorarioEmergencia` / `Push:FusoHorario` | Agendamento (padrões 20:00 / 21:00 / `America/Sao_Paulo`) |

- `google-services.json` do app **não é segredo** (identifica o projeto Firebase),
  mas só entra no repo quando o projeto Firebase existir (DECISÃO PENDENTE 1).
- Sem credencial: workers sobem desativados com aviso em log (RF-606.1) — deploy
  da Fase 6 não depende do Firebase estar pronto para a API continuar no ar.

## Correctness Properties

- Um usuário recebe **no máximo um** push de cada tipo por dia, mesmo com restart
  da API, janela de recuperação ou ciclos sobrepostos (unicidade no banco).
- Push só sai para usuário sem check-in no(s) dia(s) da regra **no instante do
  ciclo** — check-in feito antes do horário cancela o lembrete daquele dia.
- Device token pertence a um único usuário por vez; trocar de conta no aparelho
  move o token, nunca duplica.
- Conta excluída apaga tokens e histórico junto (cascade) — nenhum push póstumo.
- Falha de push (provedor fora, sem credencial, token inválido) nunca derruba a
  API nem bloqueia login/check-in no app.
- O `usuario_id` dos endpoints vem do JWT, nunca do corpo da requisição.

## Error Handling

| Cenário | Tratamento |
|---|---|
| API sem credencial FCM | Workers desativados, aviso em log, API normal (RF-606.1) |
| API fora do ar às 20h/21h | Janela de recuperação no mesmo dia (DECISÃO PENDENTE 3) ou perde o dia |
| Token inválido/não registrado | Apaga o token, segue o ciclo (RF-604.1) |
| Erro transitório do provedor | Mantém token, loga, sem registro de sucesso (nova tentativa na recuperação) |
| Usuário sem token / permissão negada | Ignorado no ciclo, apenas log (RF-602.3) |
| Registro de token falha no app | Não bloqueia login/uso; tenta na próxima abertura |
| Exceção inesperada no worker | Log de erro, ciclo seguinte normal, API intacta |

## Testing Strategy

- **Unitários** (`Api.Tests`): elegibilidade 20h e D+2 com data de referência fixa
  (com/sem check-in, com/sem token, já enviado hoje), idempotência, token
  inválido removido vs. erro transitório mantido, cálculo do próximo disparo e da
  janela de recuperação com `TimeProvider` falso, upsert/troca de dono do token.
  `IPushNotificationService` mockado (Moq) — nenhum teste chama o FCM real.
- **Integração** (`Api.IntegrationTests`): migration V006, upsert de token,
  unicidade de `notificacoes_enviadas`, cascade ao excluir conta.
- **Mobile** (`Mobile.Tests`): `PushTokenMobileService` registra no login, remove
  no logoff, falha de registro não bloqueia — com `IApiClient` mockado.
- **E2E manual (Android real):** permissão concedida/negada, push chegando com app
  fechado, toque abrindo o Check-in, lembrete não chegando após check-in feito.
  Depende do projeto Firebase existir (DECISÃO PENDENTE 1).
