# Tasks — Fase 6: Lembretes Locais de Check-in

> Remapeamento declarado: o cronograma original previa 6.1 FCM/APNs, 6.2 device
> token, 6.3/6.4 workers no servidor e 6.5 testes. Com a correção de rumo de
> 2026-12-30 (lembrete local, sem servidor), as tasks viram 6.1–6.4 abaixo, só
> mobile/Android. O `docs/Cronograma.md` foi ajustado no mesmo commit deste spec
> para não ficar factualmente errado.
>
> Cada task é implementável e testável separadamente, nesta ordem, em branch a
> partir de `dev-refatoracao`. Merge é do Carlos.

## 6.1 — Regras de elegibilidade + serviço (sem Android)

- [x] Constantes: horários 20h/21h, título e textos aprovados, num lugar só
- [x] `IAgendadorLembretes` + `LembreteAgendado` (tipo + instante) na
      Mobile.Application, com implementação no-op para não-Android
- [x] `ILembreteCheckinService`: dado último check-in (ou primeiro login) e
      agora, calcula os próximos alarmes conforme as definições do requirements
      (D, lembrete 1 diário até D+2, lembrete 2 único em D+2 21h, silêncio depois)
- [x] Estado em `Preferences` (usuário, último check-in, primeiro login, aviso
      de permissão) lido/gravado pelo serviço
- [x] Testes unitários da matriz de datas/horas com relógio injetado, incluindo
      nunca fez check-in e idempotência do recálculo
- **Aceite:** Build & Test verde; nenhum código Android nesta task

## 6.2 — Agendamento Android + permissões

- [x] Manifest: `POST_NOTIFICATIONS`, `RECEIVE_BOOT_COMPLETED`, receivers
- [x] Implementação Android de `IAgendadorLembretes` com `AlarmManager`
      (exato se `CanScheduleExactAlarms`, senão inexato `SetAndAllowWhileIdle`;
      sem pedir `SCHEDULE_EXACT_ALARM` nesta fase), request codes fixos por tipo
- [x] Canal de notificação `lembretes_checkin` + exibição com título/textos das
      constantes; toque abre o app na tela de check-in (extra de rota)
- [x] `LembreteReceiver`: exibe e reagenda o próximo a partir do estado salvo
- [x] `BootReceiver` (`BOOT_COMPLETED`/`MY_PACKAGE_REPLACED`): reagenda do estado
- [x] Pedido de `POST_NOTIFICATIONS` no primeiro login, com explicação; negada,
      aviso único e app segue normal (RF-606)
- **Aceite:** compila para Android; XAML/manifest conferidos (CI não compila o
      MAUI — declarar); comportamento só o aparelho real prova (6.4)

## 6.3 — Integração nos fluxos

- [x] Login/cadastro: agendar; abertura do app logado: recalcular
- [x] Check-in salvo (online/offline): atualizar estado e reagendar
- [x] Sync pull concluído: recalcular
- [x] Logoff: cancelar todos; exclusão de conta: cancelar + apagar estado;
      troca de conta sem resíduo
- [x] Falhas de agendamento só registram log, nunca bloqueiam o fluxo
- [x] Testes do serviço com agendador falso cobrindo cada ponto de chamada
- **Aceite:** Build & Test verde com os testes novos ativos

## 6.4 — Testes finais + roteiro em aparelho real

- [x] Revisar cobertura das regras (RF-601 a RF-607) e fechar lacunas
      (revisão de 2026-12-30; matriz abaixo; 7 testes novos em
      `LembreteCheckinServiceTests`: textos/horários literais aprovados,
      fronteira exata das 21h do D+2, lembrete do segundo dia atrasado,
      recálculo após mudança de relógio (RF-607.3), leitura de check-ins
      falhando mantém o estado, e best-effort quando o agendador lança)
- [x] Roteiro manual no Redmi Note 12 do Carlos registrado em
      `roteiro-manual-redmi.md` (nesta pasta), com o atalho do relógio
      adiantado e seus cuidados: permissão concedida e negada; lembrete 20h
      sem check-in; com check-in não toca; lembrete 21h do D+2; toque abre o
      check-in; app fechado; reboot do aparelho; logoff cancela; atraso real
      do alarme inexato no HyperOS
- [ ] **Executar o roteiro no aparelho (Carlos)** e registrar o resultado
      (inclusive atraso observado) antes de considerar a fase pronta; se o
      HyperOS segurar o alarme, decidir com Carlos a orientação de
      bateria/permissão
- **Aceite:** roteiro executado e registrado; fase só fecha com o teste dele

### Matriz de cobertura RF × prova (revisão da 6.4)

| RF | Coberto por teste automatizado | Só o aparelho prova |
|---|---|---|
| RF-601.1 login agenda | `AuthMobileServiceTests` (login agenda; inválido não) | — |
| RF-601.2 abertura logado recalcula | idempotência do recálculo (`LembreteCheckinServiceTests`) | gatilho no `App.OnStart` (MAUI, fora do CI) |
| RF-601.3 sem logado, sem lembrete | cancelamento sem apagar estado | gatilho no `App.OnStart` |
| RF-601.4 boot/atualização reagenda | cálculo a partir do estado salvo | `BootReceiver` no aparelho |
| RF-602.1/602.2 20h exibe/não exibe | matriz de cálculo + `DeveExibir` + textos literais | exibição real da notificação |
| RF-602.3 disparo reagenda o próximo | cálculo do próximo alarme | `LembreteReceiver` com app fechado |
| RF-602.4 toque abre check-in | — | toque real na notificação |
| RF-603 21h do D+2 e silêncio | matriz completa, incl. fronteiras e atraso | exibição real |
| RF-604 check-in/sync reagenda | `CheckinMobileServiceTests`, `SyncServiceLembretesTests` | — |
| RF-605 logoff/exclusão/troca de conta | `LogoffServiceTests`, `ExcluirContaMobileServiceTests`, troca de usuário | — |
| RF-606 permissão | flag de aviso único no estado (troca de usuário limpa) | pedido/explicação/aviso no Android |
| RF-607.1 sem duplicar | recálculo idempotente | request codes fixos no `AlarmManager` |
| RF-607.2 sem rede | desenho local (sem chamada de rede no caminho) | disparo em modo avião (opcional no roteiro) |
| RF-607.3 relógio mudou | recálculo corrige para 20h/21h locais | — |
