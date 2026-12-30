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

- [ ] Login/cadastro: agendar; abertura do app logado: recalcular
- [ ] Check-in salvo (online/offline): atualizar estado e reagendar
- [ ] Sync pull concluído: recalcular
- [ ] Logoff: cancelar todos; exclusão de conta: cancelar + apagar estado;
      troca de conta sem resíduo
- [ ] Falhas de agendamento só registram log, nunca bloqueiam o fluxo
- [ ] Testes do serviço com agendador falso cobrindo cada ponto de chamada
- **Aceite:** Build & Test verde com os testes novos ativos

## 6.4 — Testes finais + roteiro em aparelho real

- [ ] Revisar cobertura das regras (RF-601 a RF-607) e fechar lacunas
- [ ] Roteiro manual no Redmi Note 12 do Carlos, com horários adiantados para
      teste se necessário (build de teste ou ajuste temporário declarado):
      permissão concedida e negada; lembrete 20h sem check-in; com check-in não
      toca; lembrete 21h do D+2; toque abre o check-in; app fechado; reboot do
      aparelho; logoff cancela; atraso real do alarme inexato no HyperOS
- [ ] Registrar o resultado do roteiro (inclusive atraso observado) antes de
      considerar a fase pronta; se o HyperOS segurar o alarme, decidir com
      Carlos a orientação de bateria/permissão
- **Aceite:** roteiro executado e registrado; fase só fecha com o teste dele
