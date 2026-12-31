# Requirements Document

> **Status: RASCUNHO para revisão do Carlos (2026-12-31).** Nenhuma
> implementação começa antes da aprovação deste spec (regra do
> `docs/Cronograma.md`). As decisões em aberto estão marcadas
> **DECISÃO PENDENTE** com opções e recomendação — nenhuma foi tomada por ele.
>
> Base: `dev-refatoracao` (`866990f`, já com a Fase 6 mergeada via PR #338).
> A Fase 7 é a primeira em que o **servidor** age sozinho: até aqui, quem
> avisava era o aparelho (lembretes locais 20h/21h da Fase 6). Agora a API
> ganha o primeiro worker e passa a falar com terceiros (o contato de
> emergência), com provedor pago e custo por acionamento. É a rede de
> segurança de verdade do produto: se o celular estiver desligado, sem
> bateria ou com o app forçado a parar, os lembretes locais não tocam — mas o
> servidor continua contando os dias sem check-in no banco.

## Introduction

Regra de produto (`docs/ProvaVida.md`, `docs/Arquitetura.md` §9–§10):

- Sem check-in até as 20h do dia → lembrete local no aparelho (Fase 6).
- Segundo dia sem check-in, 21h → lembrete local de novo (Fase 6), avisando
  que o contato será acionado no dia seguinte.
- **Terceiro dia sem check-in → o servidor aciona o contato de emergência**
  por e-mail, WhatsApp e SMS **em paralelo**; se os três falharem, ligação de
  voz como fallback (esta fase).

Contexto técnico verificado na base `dev-refatoracao` (`866990f`):

- `usuarios` já guarda o contato de emergência completo
  (`contato_emergencia_nome/email/whatsapp`, todos `NOT NULL`, editáveis desde
  a Fase 5). Não falta dado — falta quem envie.
- `checkins.data` é a **data local do aparelho** (unicidade
  `(usuario_id, data)`), e o check-in pode nascer **offline** e só chegar ao
  servidor no sync seguinte (a cada 1h com internet). O servidor só conhece o
  que já sincronizou.
- `heartbeats` registra o último sinal do aparelho (a cada 3h com internet),
  sem nenhuma decisão ainda sobre ele valer como prova de vida.
- A API **não tem worker nenhum** hoje: `Program.cs` só registra
  repositórios, serviços de comando e controllers. Migrations da API até
  **V005** (heartbeats); a próxima livre é a **V006**.
- Segredos seguem o padrão de variáveis de ambiente (`DB_CONNECTION_STRING`,
  `JWT_SECRET`); `docs/Arquitetura.md` §10 já nomeia os secrets de notificação
  (`TWILIO_*`, `EMAIL_*`, injetados na VM via `/etc/provavida/env`, nunca no
  repositório) e afirma que já estão cadastrados — **a confirmar na revisão**,
  porque cadastrar secret não é o mesmo que ter conta/provedor contratado.
- A API roda numa VM Oracle de **951 MB** de RAM, instância única, dividindo
  espaço com outros serviços. O worker tem que ser leve: acordar, consultar,
  enviar, dormir.

## Definições

- **D** = data do último check-in **conhecido pelo servidor** (maior
  `checkins.data` do usuário). É a mesma noção de D da Fase 6, com uma
  diferença honesta: lá D era o último check-in **do aparelho**; aqui é o
  último que **chegou ao servidor**. Um check-in feito offline e ainda não
  sincronizado não move o D do servidor (ver risco de falso alarme, RF-701.4).
- **Episódio** = o período contínuo sem check-in que começa depois de D. Um
  episódio é identificado por `(usuario_id, D)`: se o usuário volta a fazer
  check-in, o episódio fecha; se some de novo, é outro episódio, com outro D.
  É a chave da idempotência (RF-704).
- **Acionamento** = o conjunto de tentativas (e-mail + WhatsApp + SMS, e a
  ligação se for o caso) disparado para o contato de emergência num episódio.
- **Nunca fez check-in:** sem nenhum `checkins` do usuário, D = data de
  criação da conta (`usuarios.criado_em`, convertida para o fuso do
  acionamento). Assim, conta nova abandonada também aciona o contato no
  terceiro dia — coerente com a Fase 6, onde D = primeiro login no aparelho.
  Leitura declarada; se Carlos preferir só acionar quem já fez ao menos um
  check-in, é uma linha no critério de elegibilidade.
- Exemplo com o desenho recomendado: último check-in segunda (D); terça 20h
  lembrete local; quarta 20h e 21h lembretes locais; **quinta no horário do
  acionamento (DECISÃO PENDENTE 2), sem check-in em terça, quarta e quinta
  até lá, o contato é acionado**.

## Requirements

### RF-701 — Elegibilidade do acionamento (D+3)

**User Story:** Como contato de emergência, quero ser avisado quando a pessoa
passar do limite sem dar sinal, para poder procurá-la.

#### Acceptance Criteria

1. WHEN chega o horário do acionamento em **D+3** (DECISÃO PENDENTE 2) e não
   há check-in conhecido em D+1, D+2 nem D+3 THEN o servidor SHALL acionar o
   contato de emergência do usuário
2. WHEN há check-in conhecido em qualquer dia depois de D THEN nenhum
   acionamento SHALL ocorrer por aquele episódio
3. WHEN o usuário nunca fez check-in THEN D SHALL ser a data de criação da
   conta, e o acionamento ocorre em D+3 do mesmo jeito
4. **Risco de falso alarme (declarado, não escondido):** check-in feito
   offline e ainda não sincronizado não é conhecido pelo servidor. Se o
   aparelho ficar sem internet por 3 dias mas a pessoa estiver fazendo
   check-in offline todo dia, o contato **será acionado mesmo assim**. É o
   preço de o servidor não ter como distinguir "sem internet" de "sem a
   pessoa" — e, para um app de prova de vida, errar avisando é melhor que
   errar calando. Mitigações no desenho: o texto da mensagem diz "não fez
   check-in **que chegou até nós**" (DECISÃO PENDENTE 5) e o aviso de retorno
   (DECISÃO PENDENTE 4) desfaz o susto quando o sync chegar.
5. WHEN a conta foi excluída THEN nenhum acionamento SHALL ocorrer (o usuário
   some da consulta junto com checkins e notificações, por cascade)

### RF-702 — Canais em paralelo e fallback de ligação

#### Acceptance Criteria

1. WHEN um acionamento dispara THEN e-mail, WhatsApp e SMS SHALL ser enviados
   **em paralelo** ao contato de emergência (não são tentativas sequenciais —
   `docs/Arquitetura.md` §9), cada um com o template do seu canal
   (DECISÃO PENDENTE 5)
2. WHEN **os três** canais falham (erro do provedor, número/e-mail inválido,
   timeout) THEN o servidor SHALL ligar para o WhatsApp do contato
   (DECISÃO PENDENTE 6)
3. WHEN ao menos um canal confirma envio THEN nenhuma ligação SHALL ser feita
   por esse acionamento — *leitura declarada*: "confirmar envio" é o provedor
   aceitar a mensagem, não a pessoa ler. Esperar leitura/entrega de verdade
   exigiria webhook de status de cada provedor e atrasaria a ligação em
   horas; se Carlos quiser esse critério, é a DECISÃO PENDENTE 6 que muda.
4. WHEN um canal falha e os outros não THEN a falha SHALL ficar registrada
   (RF-705) e nenhum reenvio automático SHALL ocorrer fora do fallback —
   repetir mensagem que já chegou por outro canal só assusta o contato duas
   vezes. *Leitura declarada.*
5. WHEN o contato não tem WhatsApp no aparelho (número só de SMS/voz) THEN o
   canal WhatsApp falha, os outros seguem, e a ligação de fallback usa o
   mesmo número

### RF-703 — Dias seguintes ao acionamento

> Depende da **DECISÃO PENDENTE 3** (acionar uma vez por episódio vs repetir).
> O desenho recomendado é **uma vez por episódio**, com repetição apenas se
> todos os canais — incluindo a ligação — falharem.

#### Acceptance Criteria

1. WHEN o contato já foi acionado num episódio THEN nenhum novo acionamento
   SHALL ocorrer pelo mesmo episódio enquanto não houver check-in novo
   (desenho recomendado; alternativa na DECISÃO PENDENTE 3)
2. WHEN todos os canais e a ligação falharam num acionamento THEN o servidor
   SHALL tentar de novo no dia seguinte, no mesmo horário, até conseguir ao
   menos um canal ou o usuário fazer check-in — contato inalcançável num dia
   pode estar alcançável no outro. *Leitura declarada.*
3. WHEN o usuário faz check-in depois do acionamento THEN o episódio fecha e
   o próximo sumiço é um episódio novo, com acionamento próprio

### RF-704 — Idempotência: nunca acionar duas vezes pelo mesmo episódio

#### Acceptance Criteria

1. WHEN o worker roda mais de uma vez no mesmo dia (reinício da API, janela
   de recuperação, deploy) THEN SHALL existir no máximo **um acionamento por
   episódio** — a trava é a unicidade `(usuario_id, data_ultimo_checkin)` na
   tabela de notificações (design), não a memória do processo
2. WHEN a API cai no meio de um acionamento (alguns canais enviados, outros
   não) THEN ao voltar ela SHALL completar só o que falta, sem reenviar o que
   já foi registrado como enviado
3. WHEN dois ciclos do worker se sobrepõem THEN o segundo SHALL enxergar o
   acionamento já registrado e não duplicar (instância única na VM, mas o
   desenho não depende disso)

### RF-705 — Registro histórico de cada tentativa

#### Acceptance Criteria

1. WHEN qualquer tentativa de envio acontece (cada canal, cada ligação, cada
   repetição) THEN SHALL ficar registrada: usuário, episódio (D), canal,
   destino, instante, resultado (enviado/falhou), identificador do provedor
   quando houver e motivo da falha quando houver
2. WHEN o painel administrativo (Fase 8) consultar o histórico THEN ele SHALL
   conseguir listar acionamentos por usuário e por período a partir desse
   registro, sem depender de log de arquivo
3. O registro SHALL NOT guardar o corpo integral da mensagem com dados além
   do necessário — template + parâmetros bastam para reconstruir o que foi
   dito. *Leitura declarada (minimização de dado pessoal de terceiro).*

### RF-706 — Aviso de retorno (usuário voltou)

> Depende da **DECISÃO PENDENTE 4**. Desenho recomendado: **avisar sim**, uma
> vez, pelos canais que funcionaram no acionamento.

#### Acceptance Criteria

1. WHEN o usuário faz check-in (e ele chega ao servidor) depois de o contato
   ter sido acionado num episódio THEN o servidor SHALL enviar ao contato um
   aviso de que a pessoa voltou a fazer check-in, uma única vez por episódio
2. WHEN nenhum acionamento tinha ocorrido THEN nenhum aviso de retorno SHALL
   ser enviado — check-in normal não gera mensagem para o contato
3. O aviso de retorno SHALL usar só os canais que confirmaram envio no
   acionamento (não insistir no canal que falhou)

### RF-707 — Contato desatualizado e dados inválidos

#### Acceptance Criteria

1. WHEN o e-mail ou o WhatsApp do contato é inválido para o provedor THEN
   aquele canal falha, fica registrado, e os demais seguem (RF-702.4)
2. O sistema SHALL NOT tentar adivinhar/corrigir dado do contato nem procurar
   outro destino — quem mantém o contato atualizado é o usuário, na tela de
   perfil (Fase 5)
3. WHEN o usuário altera o contato de emergência no meio de um episódio THEN
   o próximo acionamento (ou repetição) SHALL usar os dados novos

### RF-708 — Segredos, custo e modo desativado

#### Acceptance Criteria

1. Credenciais de provedor SHALL viver só em variável de ambiente na VM
   (`/etc/provavida/env`, padrão do `docs/Arquitetura.md` §10), nunca no
   repositório, nunca em log
2. WHEN as credenciais de um canal não estão configuradas THEN aquele canal
   SHALL ficar desativado sem derrubar a API nem os outros canais, e o worker
   SHALL registrar que pulou o canal por falta de configuração — é o que
   permite subir a fase por partes e testar sem contratar tudo de uma vez
3. Cada acionamento tem custo real (DECISÃO PENDENTE 1); o desenho SHALL
   evitar gasto inútil: um acionamento por episódio (RF-704), sem reenvio de
   canal que já confirmou, sem mensagem para conta excluída
4. Nenhum teste automatizado SHALL enviar mensagem real nem gastar crédito —
   provedores entram atrás de interfaces com fakes (design)

## Decisões pendentes (Carlos decide, uma a uma)

### DECISÃO PENDENTE 1 — Provedor(es) e custo

`docs/Arquitetura.md` §10 já propõe **Twilio** para WhatsApp+SMS+voz e
**Gmail SMTP** para e-mail, com secrets nomeados. Falta confirmar se isso é
decisão tomada ou só rascunho — e se as contas existem.

- **Opção A (recomendada): Twilio para os três canais de telefone + Gmail
  SMTP para e-mail**, como a Arquitetura já desenha. Um provedor só para
  WhatsApp/SMS/voz simplifica conta, saldo e SDK; e-mail pelo Gmail é grátis
  (App Password, limite diário folgado para o volume esperado).
- **Opção B: provedores separados** (ex.: WhatsApp Business direto da Meta,
  SMS/voz de provedor brasileiro). Pode sair mais barato por mensagem no
  Brasil, mas são 2–3 contas, SDKs e saldos para administrar.
- **Custo estimado no Brasil (a confirmar na contratação, preços mudam):**
  SMS nacional na Twilio na casa de **R$ 0,10–0,30 por mensagem**; WhatsApp
  por conversa iniciada pela empresa, algo como **R$ 0,20–0,50**; ligação de
  voz **R$ 0,20–0,60 por minuto**; número de telefone do provedor com
  mensalidade pequena (poucos dólares). Ou seja: **cada acionamento completo
  custa menos de R$ 1** no volume atual — o custo relevante é manter a conta
  ativa, não o episódio. *Estimativas de ordem de grandeza, não cotação.*
- Atenção WhatsApp: mensagem iniciada pela empresa fora da janela de 24h
  exige **template aprovado pela Meta** e número registrado no WhatsApp
  Business — não é só ligar a API. Isso entra no roteiro da task 7.2 e pode
  levar dias de aprovação; começar cedo importa.

### DECISÃO PENDENTE 2 — Horário do acionamento em D+3 e fuso

- **Recomendado: 09h de Brasília (America/Sao_Paulo) em D+3**, com janela de
  recuperação no mesmo dia se a API estiver fora do ar (design). Raciocínio:
  os lembretes locais já gritaram terça 20h e quarta 20h/21h; quinta de manhã
  é hora em que o contato está acordado e pode agir no mesmo dia. Acionar de
  madrugada assusta e ninguém resolve nada às 3h.
- Alternativas: 21h de D+3 (fecha o terceiro dia inteiro antes de avisar —
  mais paciente, um dia mais tarde na prática); 12h; ou horário configurável
  por usuário (mais peça, fuso por usuário — não recomendado nesta fase).
- Fuso fixo America/Sao_Paulo para todos, como o restante do desenho: o
  check-in usa a data do aparelho, mas o acionamento é do servidor. Usuário
  em outro fuso pode ser acionado algumas horas "antes" no relógio dele —
  limite aceito e declarado, igual ao que seria na Fase 6 se o lembrete
  fosse do servidor.

### DECISÃO PENDENTE 3 — Repetir nos dias seguintes?

- **Recomendado: uma vez por episódio** (RF-703.1), repetindo só se nenhum
  canal conseguiu entregar (RF-703.2). O contato já sabe; repetir todo dia
  vira spam e pode fazer a pessoa bloquear o número — aí o próximo episódio
  de verdade não chega.
- Alternativa: repetir a cada dia sem check-in (D+3, D+4, D+5...) até voltar.
  Mais insistente, mais custo, mais risco de bloqueio. Meio-termo: repetir
  uma vez em D+5 se continuar sem check-in.

### DECISÃO PENDENTE 4 — Avisar o contato quando o usuário voltar?

- **Recomendado: sim** (RF-706), uma vez, pelos canais que funcionaram:
  *"Fulano voltou a fazer check-in hoje. Obrigado por estar por perto."* Sem
  isso, o contato fica no susto sem saber que resolveu — e no próximo
  acionamento pode levar menos a sério. Custo: mais uma mensagem por episódio.
- Alternativa: não avisar (o usuário que avise o próprio contato). Mais
  barato e mais privado, mas o falso alarme de check-in offline (RF-701.4)
  fica sem desfazer.

### DECISÃO PENDENTE 5 — Texto das mensagens por canal

Propostas para aprovar/ajustar (nome do usuário e data do último check-in
entram como parâmetros):

- **WhatsApp/SMS:** *"ProvaVida: {nome} não faz check-in desde {data} e não
  respondeu aos lembretes do aplicativo. Você é o contato de emergência
  dele(a). Por favor, tente falar com {nome} ou verificar se está tudo bem."*
- **E-mail:** assunto *"ProvaVida — {nome} está há 3 dias sem fazer
  check-in"*; corpo explicando o que é o ProvaVida, desde quando não há
  check-in que chegou ao servidor, e pedindo contato/verificação. E-mail é o
  canal que aguenta texto longo e contexto.
- **Aviso de retorno (se a decisão 4 for sim):** *"ProvaVida: {nome} voltou a
  fazer check-in hoje ({data}). Obrigado por estar por perto."*
- Nota de tom: a mensagem fala de uma pessoa possivelmente em emergência para
  um terceiro que talvez nunca tenha ouvido falar do app. Nada de linguagem de
  cobrança ou de marketing; dizer quem somos, o fato, e o pedido.

### DECISÃO PENDENTE 6 — Ligação de voz: quando, o que diz, quantas tentativas

- **Quando (recomendado):** só se e-mail, WhatsApp **e** SMS falharem no
  envio (RF-702.2/702.3) — é o fallback do cronograma e da Arquitetura.
  Alternativa mais agressiva: ligar também se ninguém confirmar leitura em
  X horas (exige webhook de status; mais peça, mais custo, mais susto).
- **O que diz:** voz robótica (TTS) repetindo a mensagem curta duas vezes:
  *"Aqui é o ProvaVida, aplicativo de prova de vida. {nome} não faz check-in
  há três dias e você é o contato de emergência. Por favor, tente falar com
  {nome}. Repetindo: ..."*. Sem pedir dado nenhum, sem menu, sem "aperte 1"
  — ligação pedindo tecla parece golpe.
- **Tentativas (recomendado):** até **2 tentativas** no mesmo acionamento,
  espaçadas (ex.: 30 min), se a primeira não for atendida; caixa postal conta
  como não atendida para a segunda tentativa, mas a mensagem pode ser
  deixada nela. Depois disso, entra a repetição do dia seguinte (RF-703.2).

### DECISÃO PENDENTE 7 — Heartbeat recente adia o acionamento?

O aparelho manda heartbeat a cada 3h quando tem internet. Se houve heartbeat
ontem mas check-in não vem há 3 dias, o celular está ligado e com rede — mas
isso prova o **aparelho**, não a **pessoa** (foi o raciocínio da Fase 6 para
o lembrete local: heartbeat não conta).

- **Recomendado: não adia.** Aciona em D+3 do mesmo jeito. Celular ligado na
  tomada com a pessoa caída no banheiro é exatamente o cenário que o app
  existe para cobrir; heartbeat recente não pode calar o alarme.
- Uso legítimo do heartbeat aqui: **informação na mensagem** ("o celular
  dele(a) foi visto online pela última vez em {data/hora}"), que ajuda o
  contato a decidir o que fazer. Proposta incluída no design como parâmetro
  opcional do template — Carlos aprova ou corta junto com a decisão 5.

## Limites honestos (não são defeitos, são do desenho)

- **Falso alarme é possível** (RF-701.4): sem internet por 3 dias com
  check-in offline diário aciona o contato. O aviso de retorno desfaz, mas o
  susto acontece. O desenho prefere esse erro ao contrário.
- **Contato desatualizado não tem conserto automático** (RF-707): se o
  WhatsApp do contato mudou e o usuário não atualizou o perfil, a mensagem
  vai para o número velho ou falha. Os três canais em paralelo reduzem, não
  eliminam.
- **Provedor fora do ar / saldo zerado** derruba canal igual a número errado:
  fica registrado e a ligação/repetição tenta cobrir, mas conta sem saldo é
  falha silenciosa até alguém olhar o histórico (Fase 8) ou o log.
- **O servidor não sabe se o contato agiu.** Entrega confirmada pelo provedor
  não é pessoa avisada, e pessoa avisada não é socorro prestado. O ProvaVida
  avisa; quem resolve é gente.
- **VM única:** se a VM cair por dias, o acionamento atrasa junto (janela de
  recuperação cobre horas, não dias). Alta disponibilidade está fora do
  escopo e do orçamento atual.
