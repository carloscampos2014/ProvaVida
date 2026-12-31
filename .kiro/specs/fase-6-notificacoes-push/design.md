# Design Document

> Desenho **local** aprovado nas decisões de 2026-12-30 (ver requirements).
> Nada de FCM, device token, endpoint novo, migration ou worker na API.
> Só Android nesta fase.

## Visão geral

```
Login / abertura / check-in / sync / boot
        │
        ▼
ILembreteCheckinService (Mobile.Application)
  regras puras: dado D (último check-in) e agora → próximos alarmes
        │
        ▼
IAgendadorLembretes (interface, Mobile.Application)
        │  implementação Android
        ▼
AlarmManager ──► LembreteReceiver (BroadcastReceiver)
                      │ exibe notificação (canal "lembretes")
                      │ reagenda o próximo (RF-602.3)
                      └ toque → MainActivity → tela de check-in
```

## Camadas

### Regras (Mobile.Application, testável sem Android)

- `ILembreteCheckinService` / `LembreteCheckinService`: recebe o último
  check-in local (via `ICheckinRepository.GetByUsuarioIdAsync`, já existente,
  ordenado desc) e o relógio (`TimeProvider`/`IClock` do padrão do projeto, se
  houver; senão injetar `Func<DateTime>` — declarar na implementação), e calcula
  a lista de alarmes pendentes:
  - próximo lembrete 1: hoje 20h se ainda não passou e não houve check-in hoje;
    senão amanhã 20h — mas nunca depois de D+2 (depois do lembrete 2, silêncio);
  - lembrete 2: D+2 21h, se ainda não passou e não houve check-in depois de D.
  - Sem check-in algum: D = data do primeiro login neste aparelho, guardada no
    estado (abaixo); se nem isso existir (instalação antiga atualizada), D =
    hoje, e o estado é gravado nesse primeiro recálculo.
- Textos e horários são constantes nomeadas num lugar só
  (`LembretesCheckinConstantes`: 20h, 21h, título e corpos aprovados).

### Agendamento (interface + implementação Android)

- `IAgendadorLembretes` (Mobile.Application): `AgendarAsync(IReadOnlyList<LembreteAgendado>)`
  e `CancelarTodosAsync()`. `LembreteAgendado` = tipo (20h/21h) + instante local.
- Implementação em `Platforms/Android` do projeto App (código de plataforma
  próprio, **sem pacote novo** — nada de Plugin.LocalNotification e afins;
  `AlarmManager` + `NotificationManager` do Android bastam e evitam dependência
  com ciclo de vida próprio). Para plataformas não-Android, implementação
  vazia (no-op) registrada no DI, para o app continuar compilando nos outros
  targets do `.csproj`.
- Cada tipo usa um `PendingIntent` com request code fixo e distinto
  (ex.: 6001 lembrete 1, 6002 lembrete 2), `FLAG_UPDATE_CURRENT | FLAG_IMMUTABLE`
  — reagendar substitui o anterior, o que garante o RF-607.1 sem controle extra.
- **Exato vs. inexato (leitura declarada):** alarme exato no Android 12+ exige
  `SCHEDULE_EXACT_ALARM` (concedida pelo usuário nas configurações; no Android
  14 vem negada por padrão para a maioria dos apps) e `USE_EXACT_ALARM` é
  restrita pela política da Play a apps de despertador/calendário — não é o
  nosso caso e não será pedida. Portanto: se `AlarmManager.CanScheduleExactAlarms`
  for verdadeiro, usar `SetExactAndAllowWhileIdle`; senão, `SetAndAllowWhileIdle`
  (inexato, pode atrasar minutos em Doze). **Não** pedir a permissão de alarme
  exato nesta fase: lembrete das 20h não precisa de precisão de segundo, e cada
  tela de permissão a mais é atrito. Se o teste em aparelho real mostrar atraso
  grande, revisitar.
- Canal de notificação `lembretes_checkin`, importância padrão/alta o bastante
  para aparecer na tela de bloqueio, criado na primeira exibição/agendamento.
  Ícone pequeno: reaproveitar o ícone do app se não houver drawable próprio
  (declarar na implementação; ícone monocromático dedicado é melhoria visual,
  não requisito).
- Toque na notificação: `PendingIntent` de activity para a `MainActivity` com
  extra indicando a rota de check-in; `App`/Shell trata o extra na abertura e
  navega para a tela de check-in (se não logado, cai no fluxo normal de login).

### Receiver e estado

- `LembreteReceiver : BroadcastReceiver` em `Platforms/Android`, declarado no
  `AndroidManifest.xml` (exported=false), recebendo o tipo do lembrete no extra.
  Ao disparar: confere a permissão de notificação, exibe a notificação do tipo,
  e **reagenda o próximo** a partir do estado salvo (RF-602.3) — sem isso, com o
  app fechado por dias, só o primeiro lembrete tocaria.
- `BootReceiver` para `BOOT_COMPLETED` e `MY_PACKAGE_REPLACED`
  (permissão `RECEIVE_BOOT_COMPLETED` no manifest): reagenda a partir do estado
  salvo (RF-601.4). Alarmes do `AlarmManager` não sobrevivem a reboot nem a
  atualização do app — daí o receiver.
- **Estado do agendamento** em `Preferences` (MAUI Essentials, já disponível):
  `lembretes.usuario_id`, `lembretes.ultimo_checkin` (yyyy-MM-dd ou vazio),
  `lembretes.primeiro_login` (yyyy-MM-dd), `lembretes.permissao_avisada` (bool).
  O receiver roda sem o contêiner DI do MAUI estar necessariamente vivo, então
  ele lê esse estado enxuto em vez de abrir o SQLite; quem mantém o estado
  atualizado é o serviço nos pontos de chamada abaixo. Se o estado estiver
  ausente/inconsistente no receiver, ele não exibe nada e não reagenda (a
  próxima abertura do app recalcula do banco).
- Permissão `POST_NOTIFICATIONS` declarada no manifest e pedida em runtime no
  primeiro login (Android 13+; em versões anteriores não existe). Negada:
  alarmes continuam agendados, o receiver simplesmente não consegue exibir;
  aviso único ao usuário via flag `permissao_avisada` (RF-606.2).

## Pontos de chamada

| Evento | Ação |
|---|---|
| Login/cadastro concluído | pedir permissão (1ª vez) + recalcular/agendar |
| Abertura do app logado (`App.OnStart`, após migrations/sessão) | recalcular/agendar |
| Check-in salvo localmente | atualizar estado + recalcular/agendar |
| Sync pull concluído | recalcular/agendar (check-in de outro aparelho) |
| Disparo do alarme (receiver) | exibir + agendar o próximo |
| Boot / atualização do app | reagendar do estado salvo |
| Logoff | cancelar todos |
| Exclusão de conta | cancelar todos + apagar estado |
| Troca de conta no aparelho | estado sobrescrito no novo login (RF-605.3) |

Falha ao agendar/cancelar nunca bloqueia login, check-in ou logoff: registrar
em log e seguir (mesmo espírito best-effort do `LogoffService`).

## O que NÃO muda

- API, banco do servidor, migrations: nada. Sem endpoint, sem V006.
- SQLite mobile: nenhuma tabela nova (estado em `Preferences`).
- Workers existentes (`SyncWorker`, `HeartbeatWorker`): intocados.
- Fase 7 continua desenhada no servidor, contando dias sem check-in no banco.

## Testes

- Unitários das regras (`ProvaVida.Mobile.Tests`, sem Android): matriz de
  D/hoje/hora → alarmes esperados, incluindo nunca fez check-in, check-in hoje,
  D+1, D+2 antes/depois das 21h, depois do lembrete 2 (silêncio), e recálculo
  idempotente. Relógio injetado, datas fixas no passado/futuro determinísticas.
- Serviço com agendador falso (fake de `IAgendadorLembretes`): login agenda,
  check-in reagenda, logoff/exclusão cancelam.
- Android de verdade não roda no CI (projeto MAUI fora do Build & Test):
  roteiro manual em aparelho real na task 6.4 — permissão concedida/negada,
  lembrete com app fechado, reboot, toque abrindo o check-in, atraso do alarme
  inexato no aparelho do Carlos (Redmi Note 12 / HyperOS, que é agressivo com
  bateria — se o HyperOS segurar o alarme, registrar e avaliar orientação ao
  usuário sobre bateria do app).

## Limites

Os do requirements: aparelho desligado/app forçado a parar = sem lembrete;
alarme inexato pode atrasar minutos; servidor não sabe da entrega. Aceitos por
Carlos ao trocar push do servidor por alarme local em 2026-12-30.
