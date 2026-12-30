# Requirements Document

> **Status: RASCUNHO para revisão (2026-12-30).** Nenhuma implementação começa antes da
> aprovação deste spec (regra do `docs/Cronograma.md`). Itens marcados
> **DECISÃO PENDENTE** precisam da escolha do Carlos; cada um traz opções e uma
> recomendação fundamentada. O restante propõe o padrão mais simples coerente com a
> arquitetura existente (`docs/Arquitetura.md`).

## Introduction

A Fase 6 implementa notificações push do servidor para o celular do usuário
(cronograma 6.1–6.5): integração com o provedor de push, registro do device token
pelo app, worker das 20h para quem não fez check-in no dia
(`NotificacaoPushUsuarioWorker`) e worker das 21h do segundo dia sem check-in
(`NotificacaoPushEmergenciaWorker`), com testes da elegibilidade.

Regras de produto já documentadas (`docs/ProvaVida.md`, `docs/Arquitetura.md` §9):

- Sem check-in até as 20h do dia → push no celular do usuário.
- Dois dias seguidos sem check-in, até as 21h do segundo dia → push no celular do usuário.
- No terceiro dia, o contato de emergência é acionado — isso é a **Fase 7**, fora deste spec.

Contexto técnico verificado na branch `dev-refatoracao` (head `73c13d1`):

- A API **ainda não tem nenhum worker**; os únicos `BackgroundService` são
  `SyncWorker` (1h) e `HeartbeatWorker` (3h) no mobile.
- Check-in é um por dia: tabela `checkins` com `data DATE` e unicidade
  `(usuario_id, data)`; a data é a **data local do aparelho** (`DateTime.Today` no
  `CheckinMobileService`). A API não impõe fuso próprio sobre `data`.
- Heartbeats ficam em `heartbeats (usuario_id, recebido_em)` (migration V005).
- Migrations da API vão até V005; a próxima livre é **V006**.
- `usuarios` e `checkins` têm `ON DELETE CASCADE` nas FKs filhas — excluir a conta
  apaga os registros dependentes.
- O app MAUI tem targets Android/iOS/MacCatalyst/Windows no `.csproj`, mas o uso
  real hoje é Android; o `AndroidManifest.xml` ainda não declara permissão de
  notificação.

## Requirements

### RF-601 — Registro e manutenção do device token

**User Story:** Como usuário logado, quero que o app registre meu aparelho no
servidor, para que eu possa receber o lembrete de check-in mesmo com o app fechado.

#### Acceptance Criteria

1. WHEN o usuário faz login (inclusive login silencioso) THEN o app SHALL enviar o
   device token atual à API (`PUT /device-token`, autenticado por JWT)
2. WHEN o provedor gera um token novo para o aparelho (rotação) THEN o app SHALL
   reenviar o token à API na próxima oportunidade (abertura do app logado ou login)
3. WHEN o mesmo token é registrado de novo para o mesmo usuário THEN a API SHALL
   apenas atualizar `atualizado_em` (upsert), sem duplicar registro
4. WHEN um token já registrado para outro usuário é registrado para um novo usuário
   (aparelho trocou de conta) THEN a API SHALL mover o token para o novo usuário —
   um token pertence a um único usuário por vez
5. WHEN o usuário faz logoff THEN o app SHALL pedir a remoção do token
   (`DELETE /device-token`) antes de limpar a sessão local; se a chamada falhar
   (sem internet), o logoff SHALL continuar normalmente
6. WHEN a conta é excluída THEN os device tokens do usuário SHALL ser apagados
   junto (cascade), sem push posterior
7. WHEN o usuário nega a permissão de notificação THEN o app SHALL continuar
   funcionando normalmente (check-in, sync, heartbeat), apenas sem push

### RF-602 — Push das 20h (sem check-in no dia)

**User Story:** Como usuário que esqueceu o check-in, quero ser lembrado às 20h,
para provar que estou bem antes de o dia acabar.

#### Acceptance Criteria

1. WHEN chega o horário agendado (20h, fuso da DECISÃO PENDENTE 3) THEN o worker
   SHALL selecionar usuários **sem** check-in com `data` = dia corrente e com pelo
   menos um device token registrado
2. WHEN o usuário já fez check-in no dia THEN nenhum push SHALL ser enviado a ele
3. WHEN o usuário não tem device token THEN ele SHALL ser apenas ignorado (log),
   sem erro no ciclo
4. WHEN o push já foi enviado ao usuário naquele dia THEN o worker SHALL NOT
   reenviar, mesmo se executado de novo (idempotência por registro de envio)
5. WHEN o usuário faz check-in depois do push THEN nada mais SHALL ser enviado
   naquele dia e o ciclo do dia seguinte SHALL tratá-lo normalmente
6. WHEN o envio para um usuário falha THEN o worker SHALL registrar a falha e
   continuar com os demais usuários do ciclo

### RF-603 — Push das 21h do segundo dia (D+2)

**User Story:** Como usuário há dois dias sem check-in, quero um alerta mais forte
às 21h do segundo dia, antes de o contato de emergência ser acionado (Fase 7).

#### Acceptance Criteria

1. WHEN chega o horário agendado (21h, fuso da DECISÃO PENDENTE 3) THEN o worker
   SHALL selecionar usuários sem check-in no dia corrente **e** sem check-in no
   dia anterior (dois dias seguidos), com device token registrado
2. WHEN o usuário fez check-in em qualquer um dos dois dias THEN nenhum push D+2
   SHALL ser enviado a ele
3. WHEN o push D+2 já foi enviado ao usuário naquele dia THEN o worker SHALL NOT
   reenviar (idempotência, mesma regra do RF-602.4)
4. WHEN o usuário recebe o push D+2 THEN o texto SHALL ser distinto do push das
   20h (DECISÃO PENDENTE 4), deixando claro que é o segundo dia
5. WHEN o usuário volta a fazer check-in THEN a contagem de dias sem check-in
   SHALL zerar para os ciclos seguintes

### RF-604 — Token inválido e limpeza

**User Story:** Como sistema, quero descartar tokens mortos, para não acumular
envios inúteis nem mascarar quem realmente recebe.

#### Acceptance Criteria

1. WHEN o provedor responde que o token é inválido/não registrado THEN a API SHALL
   apagar aquele device token
2. WHEN o provedor responde erro transitório (rede, 5xx, quota) THEN o token
   SHALL ser mantido e a falha registrada em log
3. WHEN um usuário tem vários tokens e um é inválido THEN só o inválido SHALL ser
   apagado; os demais continuam recebendo

### RF-605 — Registro de envios (idempotência e histórico)

**User Story:** Como sistema, quero registrar cada push enviado, para nunca mandar
duas vezes no mesmo dia e para o painel admin (Fase 8) mostrar o histórico.

#### Acceptance Criteria

1. WHEN um push é enviado com sucesso THEN SHALL existir registro com usuário,
   tipo (20h ou D+2), data de referência e instante do envio
2. WHEN o worker roda duas vezes no mesmo dia (restart da API, janela de
   recuperação) THEN o registro existente SHALL impedir o segundo envio ao mesmo
   usuário pelo mesmo tipo no mesmo dia
3. WHEN o envio falha para todos os tokens do usuário THEN nenhum registro de
   sucesso SHALL ser gravado (permitindo nova tentativa na janela de recuperação,
   se ela existir — DECISÃO PENDENTE 3)

### RF-606 — Configuração e segredos

**User Story:** Como mantenedor, quero a credencial do provedor fora do repositório,
seguindo o padrão dos demais secrets (`docs/Arquitetura.md` §10).

#### Acceptance Criteria

1. WHEN a API sobe sem a credencial de push configurada THEN ela SHALL subir
   normalmente, com os workers de push desativados e aviso em log (push não pode
   derrubar a API)
2. WHEN a credencial está configurada via variável de ambiente THEN os workers
   SHALL enviar normalmente
3. Nenhuma credencial de push SHALL ser commitada no repositório

## Decisões pendentes

### DECISÃO PENDENTE 1 — Provedor de push

- **Opção A (recomendada): Firebase Cloud Messaging (FCM).** Padrão do Android,
  gratuito, SDK oficial .NET (`FirebaseAdmin`) para a API e integração MAUI
  conhecida. Exige criar projeto no Firebase (conta Google), baixar
  `google-services.json` para o app e a chave de service account para a API.
  O FCM também entrega para iOS (via APNs por baixo), se um dia precisar.
- **Opção B: outro provedor** (ex.: OneSignal). Camada extra e conta nova, sem
  ganho claro para o tamanho do projeto.
- **Recomendação: A.** O cronograma já nomeia "FCM/APNs" (6.1) e a arquitetura
  (§9) idem. Falta só o Carlos confirmar/criar a conta Firebase.

### DECISÃO PENDENTE 2 — Plataformas: só Android ou iOS também?

- **Opção A (recomendada): só Android nesta fase.** É o aparelho real de uso; iOS
  exigiria conta Apple Developer paga, certificados APNs e um iPhone para testar.
  A abstração de envio (design) deixa a porta aberta sem custo agora.
- **Opção B: Android + iOS já.** Mais trabalho e custo antes de existir usuário iOS.
- **Recomendação: A.**

### DECISÃO PENDENTE 3 — Horário, fuso e API fora do ar

Os horários 20h/21h já estão no produto; falta o fuso de referência e o que fazer
se a API estiver fora do ar no horário.

- **Fuso — Opção A (recomendada): `America/Sao_Paulo` fixo para todos.** Simples e
  coerente com a data local do aparelho para usuários no Brasil. Limite conhecido:
  usuário em outro fuso recebe no horário de São Paulo, e a "data" do check-in é a
  do aparelho dele — pode haver desencontro de um dia nas bordas.
- **Fuso — Opção B: fuso por usuário** (app envia o fuso no registro do token).
  Correto para qualquer lugar, mas adiciona coluna, regra e testes agora.
- **API fora do ar — Opção A (recomendada): janela de recuperação.** Ao subir (e a
  cada ciclo de verificação), se o horário do dia já passou e ainda não houve
  envio, o worker envia com atraso no mesmo dia (ex.: até 23h59). O registro de
  envios (RF-605) impede duplicidade. Um lembrete atrasado ainda serve; um
  lembrete perdido, não.
- **API fora do ar — Opção B: perdeu, perdeu.** Só envia no horário exato; mais
  simples, mas um restart às 20h apaga o lembrete do dia inteiro.
- **Recomendação: fuso A + recuperação A.**

### DECISÃO PENDENTE 4 — Texto dos pushes

Propostas para aprovação/ajuste (título + corpo):

- **20h:** "ProvaVida" / "Você ainda não fez seu check-in de hoje. Toque para confirmar que está bem. 💚"
- **D+2 21h:** "ProvaVida — segundo dia sem check-in" / "Faz 2 dias que você não faz check-in. Se estiver bem, toque aqui para confirmar. Amanhã seu contato de emergência será avisado."
- **Recomendação:** aprovar ou ajustar o tom; o aviso de que o contato será
  acionado no D+2 é importante para não assustar a família sem necessidade.

### DECISÃO PENDENTE 5 — Vários aparelhos por usuário

- **Opção A (recomendada): vários device tokens por usuário.** Trocar de celular,
  reinstalar o app ou usar dois aparelhos não quebra o lembrete; o push vai para
  todos os tokens registrados. Custo: tabela própria (já prevista no design).
- **Opção B: um token por usuário** (o último registrado vence). Mais simples,
  mas aparelho antigo "rouba" ou perde o lembrete silenciosamente.
- **Recomendação: A**, com a regra do RF-601.4 (token muda de dono ao trocar de conta).

### DECISÃO PENDENTE 6 — Heartbeat recente conta como sinal de vida?

Hoje o celular manda heartbeat a cada 3h. Se o usuário não fez check-in mas o
heartbeat chegou há pouco, o aparelho está ligado e com internet.

- **Opção A (recomendada): heartbeat NÃO substitui check-in.** O produto é
  "provar que estou vivo" com ação consciente; aparelho ligado não prova nada
  sobre a pessoa. Push sai mesmo com heartbeat recente.
- **Opção B: heartbeat recente adia/cancela o push.** Menos lembretes, mas enfraquece
  exatamente a garantia que o app vende — e o contato de emergência (Fase 7)
  herdaria a mesma dúvida.
- **Recomendação: A.** (O heartbeat pode ser exibido no admin, Fase 8, como
  informação — não como critério.)

## Glossary

| Termo | Definição |
|---|---|
| Device token | Identificador que o provedor de push gera para uma instalação do app num aparelho; é o "endereço" do push |
| FCM | Firebase Cloud Messaging, serviço de push do Google (Android; também entrega iOS via APNs) |
| APNs | Apple Push Notification service, serviço de push da Apple |
| D+2 | Segundo dia seguido sem check-in (push das 21h); D+3 é o contato de emergência (Fase 7) |
| Idempotência | Rodar o worker de novo no mesmo dia não gera push duplicado |
| Janela de recuperação | Envio com atraso no mesmo dia quando a API estava fora do ar no horário agendado |
