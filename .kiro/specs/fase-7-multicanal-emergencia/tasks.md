# Tasks — Fase 7: Notificações Multicanal (Contato de Emergência)

> Numeração do `docs/Cronograma.md` mantida (7.1–7.7), sem remapeamento: o
> desenho aprovado é o do cronograma — e-mail, WhatsApp, SMS em paralelo no
> D+3, ligação de fallback, registro histórico, testes. O que o spec detalha é
> o que o cronograma não dizia: episódio/idempotência, janela de recuperação,
> modo desativado sem credencial e teste real controlado no fim.
>
> Pré-requisitos antes da 7.1: spec aprovado pelo Carlos com as 7 decisões
> pendentes fechadas; provedor(es) escolhido(s) na decisão 1. Contratar conta
> e cadastrar credencial na VM é passo do Carlos, fora do código — nenhuma
> task abaixo contrata nada nem cria conta.
>
> Cada task é implementável e testável separadamente, nesta ordem, em branch a
> partir de `dev-refatoracao`. Merge é do Carlos. Nenhum teste automatizado
> envia mensagem real nem gasta crédito (RF-708.4).

## 7.1 — Integração e-mail

- [ ] `IEmailEmergenciaService` na Api.Application (resultado tipado, sem
      exceção para falha de provedor) + implementação desativada (no-op que
      devolve `desativado`) registrada quando não há credencial
- [ ] Implementação SMTP na Api.Infrastructure conforme decisão 1
      (recomendado: Gmail com App Password), lendo `EMAIL_*` do ambiente,
      timeout próprio, sem logar credencial nem corpo da mensagem
- [ ] Template de e-mail (assunto + corpo) nas constantes, com os textos
      aprovados na decisão 5 e parâmetros nomeados
- [ ] Testes com fake: sucesso, falha do provedor, canal desativado sem rede
- **Aceite:** Build & Test verde; subir a API sem `EMAIL_*` não quebra nada

## 7.2 — Integração WhatsApp

- [ ] Pré-requisito fora do código (Carlos): número registrado no WhatsApp
      Business do provedor e **template aprovado pela Meta** para mensagem
      iniciada pela empresa — pode levar dias, começar assim que a decisão 1
      fechar
- [ ] `IWhatsAppEmergenciaService` + implementação desativada, mesmo padrão
      da 7.1
- [ ] Implementação no provedor escolhido, template aprovado com variáveis
      (nome, data), nome/ID do template registrado junto às constantes
- [ ] Normalização do telefone para E.164 (`+55` + DDD + número), testada
- [ ] Testes com fake: sucesso, número inválido, canal desativado
- **Aceite:** Build & Test verde; nenhum envio real em teste

## 7.3 — Integração SMS

- [ ] `ISmsEmergenciaService` + implementação desativada, mesmo padrão
- [ ] Implementação no provedor escolhido, texto curto aprovado na decisão 5
      (SMS tem limite de caracteres — contar e declarar se passar de um
      segmento)
- [ ] Reaproveitar a normalização E.164 da 7.2
- [ ] Testes com fake: sucesso, falha, canal desativado
- **Aceite:** Build & Test verde; nenhum envio real em teste

## 7.4 — Integração ligação de voz

- [ ] `ILigacaoEmergenciaService` + implementação desativada, mesmo padrão
- [ ] Implementação no provedor escolhido: TTS com o texto aprovado na
      decisão 6, lido duas vezes, sem menu interativo
- [ ] Tentativas conforme decisão 6 (recomendado: até 2, espaçadas, caixa
      postal conta como não atendida para a segunda)
- [ ] Testes com fake: atendida, não atendida com segunda tentativa, falha
      do provedor, canal desativado
- **Aceite:** Build & Test verde; nenhuma ligação real em teste

## 7.5 — Worker D+3 (acionamento multicanal)

- [ ] Migration **V006** `notificacoes_emergencia` com unicidade por episódio
      `(usuario_id, data_ultimo_checkin, tipo, canal)` e cascade na exclusão
      da conta
- [ ] Consulta de elegíveis: D = maior `checkins.data` ou criação da conta;
      elegível em D+3 ou mais sem acionamento com canal enviado no episódio;
      traz usuário, contato e último heartbeat (informativo)
- [ ] Serviço de acionamento na Api.Application: insere a linha antes de
      enviar (trava de idempotência), dispara e-mail + WhatsApp + SMS em
      paralelo com timeout por canal, ligação só se os três falharem,
      registra resultado de cada tentativa
- [ ] `NotificacaoMulticanalEmergenciaWorker` (BackgroundService) em
      Api.Infrastructure: horário e fuso da decisão 2, janela de recuperação
      no mesmo dia, escopo por ciclo, falha por usuário não derruba o ciclo
- [ ] Aviso de retorno conforme decisão 4 (se sim: gatilho no check-in/sync
      que chega ao servidor, uma vez por episódio, canais que funcionaram)
- [ ] Testes da matriz de elegibilidade e fallback com relógio injetado e
      fakes de canal; integração da unicidade e do cascade
- **Aceite:** Build & Test verde com os testes novos ativos; worker sobe com
  todos os canais desativados sem enviar nada

## 7.6 — Registro de notificações (histórico consultável)

- [ ] Repositório de leitura do histórico: por usuário, por período, por
      episódio — base para o dashboard de notificações da Fase 8
- [ ] Garantir que toda tentativa das tasks 7.1–7.5 grava linha completa
      (canal, destino, status, id do provedor, erro sem segredo) — revisar
      contra RF-705
- [ ] Testes das consultas de histórico
- **Aceite:** histórico responde "quem foi acionado, quando, por quais canais
  e com que resultado" só com o banco, sem depender de log

## 7.7 — Testes finais + teste real controlado

- [ ] Revisar cobertura RF-701 a RF-708 contra código e testes, fechar
      lacunas fecháveis sem provedor real, matriz RF × prova neste arquivo
- [ ] Roteiro de teste real controlado registrado junto ao spec, executado
      **com o próprio Carlos como contato de emergência** (e-mail e número
      dele) antes de qualquer terceiro: conta de teste sem check-in até o
      D+3 (ou relógio/ambiente de teste equivalente, declarado), conferir
      chegada nos três canais, forçar falha dos três para ouvir a ligação,
      conferir o histórico gravado e o custo real debitado no provedor
- [ ] **Executar o roteiro real (Carlos)** e registrar resultado e custo por
      acionamento antes de considerar a fase pronta para terceiros
- **Aceite:** roteiro executado e registrado; fase só fecha com o teste dele
