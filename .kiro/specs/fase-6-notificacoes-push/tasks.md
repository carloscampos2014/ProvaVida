# Implementation Plan

> **Status: RASCUNHO para revisão (2026-12-30).** Implementação só após aprovação do
> spec e das decisões pendentes de `requirements.md`. Numeração segue o cronograma
> (6.1–6.5), com subtasks quando a entrega é grande demais para um PR só.

## Overview

Implementar notificações push: abstração de envio + FCM na API, registro de device
token pelo app, workers das 20h e das 21h (D+2) com idempotência, e testes de
elegibilidade. Branch da fase: `feature/fase-6-push` a partir de `dev-refatoracao`
(este spec já nasce nela); cada task em branch própria ou commits separados nela,
conforme o ritmo aprovado.

## Tasks

- [ ] 6.1 Integração FCM/APNs na API
  - [ ] 6.1.1 Migration `V006__criar_tabelas_push.sql` (`device_tokens`, `notificacoes_enviadas`) + entidades `DeviceToken`/`NotificacaoEnviada` e repositórios Dapper com interfaces em `Api.Application`
  - [ ] 6.1.2 `IPushNotificationService` + `FcmPushNotificationService` (SDK `FirebaseAdmin`), credencial por variável de ambiente, implementação desativada sem credencial (API sobe igual)
  - [ ] Testes: repositórios (upsert, unicidade, cascade) e mapeamento de desfechos do FCM (sucesso / token inválido / transitório) sem chamar o FCM real
  - _Requirements: RF-604, RF-605, RF-606; DECISÕES PENDENTES 1, 2, 5_

- [ ] 6.2 Registro de device token
  - [ ] 6.2.1 API: `DeviceTokenController` (`PUT`/`DELETE /device-token`, JWT, `usuario_id` do token), DTOs no `Shared`, validator FluentValidation
  - [ ] 6.2.2 Mobile: permissão `POST_NOTIFICATIONS` (Android 13+), obtenção do token FCM, `IPushTokenMobileService` registrando no login/abertura e removendo no logoff, sem bloquear o uso em caso de falha
  - [ ] Pré-requisito externo: projeto Firebase criado e `google-services.json` no app (DECISÃO PENDENTE 1)
  - [ ] Testes: endpoint (upsert, troca de dono, remoção só do próprio token) e serviço mobile com `IApiClient` mockado
  - _Requirements: RF-601; DECISÕES PENDENTES 1, 2, 5_

- [ ] 6.3 `NotificacaoPushUsuarioWorker` (20h)
  - [ ] Elegibilidade em `NotificacaoPushService`: sem check-in no dia, com token, sem envio do tipo no dia
  - [ ] Worker agendado (fuso e janela de recuperação conforme DECISÃO PENDENTE 3), scope por ciclo, registro em `notificacoes_enviadas`, remoção de token inválido
  - [ ] Texto do push conforme DECISÃO PENDENTE 4
  - [ ] Testes: elegibilidade com data fixa, idempotência, usuário sem token, check-in feito cancela, próximo disparo/recuperação com `TimeProvider` falso
  - _Requirements: RF-602, RF-604, RF-605; DECISÕES PENDENTES 3, 4, 6_

- [ ] 6.4 `NotificacaoPushEmergenciaWorker` (21h D+2)
  - [ ] Elegibilidade D+2: sem check-in hoje e ontem, com token, sem envio do tipo no dia
  - [ ] Mesmo agendamento/idempotência da 6.3, texto distinto (DECISÃO PENDENTE 4)
  - [ ] Testes: dois dias seguidos, check-in em qualquer um dos dias cancela, volta do check-in zera a contagem
  - _Requirements: RF-603, RF-604, RF-605; DECISÕES PENDENTES 3, 4, 6_

- [ ] 6.5 Testes e validação da fase
  - [ ] Cobertura completa dos workers e da elegibilidade (unitários + integração V006)
  - [ ] **E2E Manual (Android real):** permissão concedida/negada, push com app fechado, toque abre o Check-in, sem push após check-in, push D+2 simulando datas
  - [ ] Atualizar `docs/Arquitetura.md` §9/§10 com o que foi efetivamente implementado (provedor, variáveis, horários)
  - _Requirements: RF-601 a RF-606_

## Task Dependency Graph

```json
{
  "waves": [
    { "wave": 1, "tasks": ["6.1"] },
    { "wave": 2, "tasks": ["6.2"] },
    { "wave": 3, "tasks": ["6.3"] },
    { "wave": 4, "tasks": ["6.4"] },
    { "wave": 5, "tasks": ["6.5"] }
  ]
}
```

```mermaid
graph LR
  T61[6.1-fcm-api] --> T62[6.2-device-token]
  T62 --> T63[6.3-worker-20h]
  T63 --> T64[6.4-worker-d2]
  T64 --> T65[6.5-testes-e2e]
```

## Notes

- Branch da fase: `feature/fase-6-push` a partir de `dev-refatoracao`; merge nela
  não é deploy (deploy continua sendo a integração na `master`, hoje cancelada).
- Critério global de conclusão por task: build passando + testes passando + PR aprovado.
- Nenhuma credencial FCM no repositório; `google-services.json` só entra após o
  projeto Firebase existir.
- A 6.3 e a 6.4 compartilham agendamento e idempotência: a 6.4 reaproveita a
  infraestrutura da 6.3, mudando só elegibilidade, horário e texto.
- O histórico em `notificacoes_enviadas` é a base do dashboard da Fase 8 e pode
  ser reutilizado pela Fase 7.
