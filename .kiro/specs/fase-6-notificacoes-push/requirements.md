# Requirements Document

> **Status: REVISADO com as decisões do Carlos (2026-12-30).** Nenhuma
> implementação começa antes da aprovação deste spec (regra do
> `docs/Cronograma.md`).
>
> **Correção de rumo registrada:** a primeira versão deste spec (commit
> `c52341f`) desenhava push do servidor via FCM, com device token, endpoint
> novo, migration e workers na API. Em 2026-12-30 Carlos descartou esse desenho
> — *"Esses alarmes deveriam ser acionados pelo próprio app mobile"* — e
> confirmou: **lembrete local agendado no aparelho, sem worker no servidor**.
> FCM, device token, endpoint, migration e workers na API estão fora da Fase 6.
> A pasta mantém o nome `fase-6-notificacoes-push` (nome da fase no cronograma)
> para não orfanar o histórico; o conteúdo é de lembretes locais.

## Introduction

A Fase 6 implementa **lembretes locais** no app Android: o próprio aparelho
agenda alarmes que avisam o usuário quando ele está sem check-in, sem depender
de internet nem da API no ar.

Regras de produto (`docs/ProvaVida.md`, `docs/Arquitetura.md` §9), com os
horários e textos aprovados por Carlos em 2026-12-30:

- Sem check-in até as **20h** do dia (hora local do aparelho) → notificação
  local: título **"ProvaVida"**, corpo *"Você ainda não fez seu check-in de
  hoje. Toque para confirmar que está tudo bem."*
- **Segundo dia** sem check-in, às **21h** → notificação local: título
  **"ProvaVida"**, corpo *"Faz 2 dias sem check-in. Faça o seu agora; se não
  fizer até amanhã, seu contato de emergência será avisado."*
- No terceiro dia, o contato de emergência é acionado pelo servidor — isso é a
  **Fase 7**, fora deste spec, e continua sendo a rede de segurança de verdade.

Decisões fechadas em 2026-12-30:

1. ~~Provedor FCM~~ — superada pela decisão 3.
2. **Só Android** por agora; iOS/APNs fora (sem conta Apple paga nem aparelho
   para testar).
3. **Lembrete local no app, sem worker no servidor** (correção de rumo acima).
4. **Textos aprovados literalmente** (acima).
5. **Horários fixos 20h e 21h**, hora local do aparelho, não configuráveis
   nesta fase.

Contexto técnico verificado na branch `dev-refatoracao` (head `73c13d1`):

- Check-in é um por dia: `checkins.data` é a **data local do aparelho**
  (`DateTime.Today` no `CheckinMobileService`), unicidade `(usuario_id, data)`.
  O lembrete usa a mesma noção de "hoje" — sem fuso do servidor envolvido.
- O app já tem workers mobile (`SyncWorker` 1h, `HeartbeatWorker` 3h), mas eles
  rodam com o app vivo; alarme com app fechado exige `AlarmManager` do Android.
- `AndroidManifest.xml` ainda não declara permissão de notificação nem
  receivers. `App.OnStart` já concentra a inicialização (migrations → sessão →
  sync), ponto natural de reagendamento.
- Logoff (`LogoffService`) e exclusão de conta limpam a sessão local sem
  chamada obrigatória à API — cancelar alarmes entra nesse mesmo caminho.

## Definições

- **D** = data local do último check-in registrado no aparelho. Se nunca houve
  check-in, **D** = data local do primeiro login neste aparelho (registrada no
  estado do agendamento); assim, conta nova sem check-in recebe o lembrete das
  20h já no dia seguinte ao cadastro/login, e o das 21h no outro.
- **Lembrete 1 (20h):** dispara às 20h de qualquer dia **sem** check-in naquele
  dia (ou seja, todo dia posterior a D em que ainda não houve check-in, até o
  usuário fazer check-in). Não dispara no dia D.
- **Lembrete 2 (21h do D+2):** dispara uma única vez, às 21h de **D+2**, se não
  houve check-in em D+1 nem em D+2. Depois dele, nenhum lembrete novo é
  agendado até o próximo check-in (o próximo passo é a Fase 7, no servidor).
  Exemplo: último check-in segunda (D); terça 20h lembrete 1; quarta 20h
  lembrete 1 de novo e 21h lembrete 2; quinta em diante, silêncio local.

## Requirements

### RF-601 — Agendamento ao logar e ao abrir o app

**User Story:** Como usuário logado, quero que o app agende meus lembretes
sozinho, para ser avisado se eu esquecer o check-in.

#### Acceptance Criteria

1. WHEN o usuário faz login (inclusive cadastro seguido de login) THEN o app
   SHALL agendar os próximos lembretes conforme as definições acima
2. WHEN o app é aberto já logado THEN o app SHALL recalcular e reagendar os
   lembretes a partir do último check-in local (idempotente: abrir várias vezes
   não duplica alarme)
3. WHEN não há usuário logado THEN nenhum lembrete SHALL estar agendado
4. WHEN o aparelho é reiniciado (`BOOT_COMPLETED`) ou o app é atualizado
   (`MY_PACKAGE_REPLACED`) THEN os lembretes SHALL ser reagendados a partir do
   estado salvo, sem precisar abrir o app

### RF-602 — Lembrete das 20h

#### Acceptance Criteria

1. WHEN chega 20h (hora local) de um dia sem check-in naquele dia THEN o app
   SHALL exibir a notificação com título "ProvaVida" e corpo "Você ainda não
   fez seu check-in de hoje. Toque para confirmar que está tudo bem."
2. WHEN já houve check-in naquele dia THEN nenhuma notificação das 20h SHALL
   ser exibida naquele dia
3. WHEN o lembrete das 20h dispara THEN o próximo lembrete SHALL ser agendado
   (20h do dia seguinte e, se aplicável, 21h de D+2), sem depender de o usuário
   abrir o app
4. WHEN o usuário toca na notificação THEN o app SHALL abrir na tela de
   check-in

### RF-603 — Lembrete das 21h do segundo dia

#### Acceptance Criteria

1. WHEN chega 21h de D+2 sem check-in em D+1 e D+2 THEN o app SHALL exibir a
   notificação com título "ProvaVida" e corpo "Faz 2 dias sem check-in. Faça o
   seu agora; se não fizer até amanhã, seu contato de emergência será avisado."
2. WHEN houve check-in em D+1 ou em D+2 antes das 21h THEN o lembrete 2 SHALL
   NOT ser exibido
3. WHEN o lembrete 2 já disparou THEN nenhum lembrete SHALL ser agendado de
   novo até o próximo check-in ou login

### RF-604 — Check-in cancela e reagenda

#### Acceptance Criteria

1. WHEN o usuário faz check-in (online ou offline, salvo localmente) THEN os
   lembretes pendentes SHALL ser recalculados com D = hoje: nada às 20h de hoje,
   próximo lembrete 1 amanhã às 20h se não houver check-in amanhã
2. WHEN um sync traz check-in feito em outro aparelho THEN o agendamento SHALL
   ser recalculado do mesmo jeito na próxima abertura/sync concluído

### RF-605 — Logoff e exclusão cancelam

#### Acceptance Criteria

1. WHEN o usuário faz logoff THEN todos os lembretes SHALL ser cancelados
2. WHEN a conta é excluída THEN todos os lembretes SHALL ser cancelados e o
   estado do agendamento apagado
3. WHEN outro usuário loga no mesmo aparelho THEN os lembretes SHALL ser
   agendados para a nova conta, sem resíduo da anterior

### RF-606 — Permissão de notificação

#### Acceptance Criteria

1. WHEN o usuário loga pela primeira vez (Android 13+) THEN o app SHALL pedir a
   permissão `POST_NOTIFICATIONS` explicando para que serve
2. WHEN a permissão é negada THEN o app SHALL continuar funcionando, avisar o
   usuário **uma vez** de que sem a permissão os lembretes não aparecem, e não
   insistir a cada abertura
3. WHEN a permissão é concedida depois (nas configurações do Android) THEN os
   lembretes SHALL voltar a aparecer sem precisar relogar

### RF-607 — Sem duplicar, sem depender de rede

#### Acceptance Criteria

1. WHEN o agendamento é recalculado várias vezes no mesmo estado THEN SHALL
   existir no máximo um alarme de cada tipo pendente
2. WHEN o aparelho está sem internet THEN os lembretes SHALL disparar do mesmo
   jeito (tudo é local)
3. WHEN o relógio/fuso do aparelho muda THEN o próximo recálculo (abertura do
   app ou disparo) SHALL corrigir os horários para 20h/21h locais

## Limites honestos (não são defeitos, são do desenho local)

- Celular desligado, sem bateria ou app **forçado a parar** nas configurações:
  o alarme não toca. É o preço aceito ao descartar o push do servidor; a rede
  de segurança continua sendo a Fase 7 (contato de emergência no 3º dia).
- Alarme inexato pode atrasar alguns minutos conforme o fabricante/economia de
  bateria (ver design). Para lembrete das 20h, atraso de minutos é aceitável.
- O servidor não sabe se o lembrete foi entregue ou lido — e não precisa: a
  Fase 7 conta os dias sem check-in no banco, não os lembretes.
