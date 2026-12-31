# Requirements Document

> **Status: APROVADO por Carlos em 2026-12-31** ("E-mail + WhatsApp pro
> aviso ao usuário, spec aprovado", 19:21 -03). Todas as decisões estão
> fechadas, incluindo os canais do aviso da camada 2 (RF-702.3: e-mail +
> WhatsApp). Nenhum provedor foi contratado por este spec — contratar conta
> Twilio, registrar número/template do WhatsApp e cadastrar credenciais na
> VM são passos do Carlos, fora do código.
>
> Base: `dev-refatoracao` (`866990f`, Fase 6 mergeada via PR #338).
> **Correção de rumo do Carlos (2026-12-31):** em vez do desenho inicial
> "acionar no 3º dia às 09h", reaproveitar a **regra já implementada na
> branch `backup-original`** — detecção diária, 48h sem check-in, heartbeat
> suspende, janela de graça de 6h, só então o contato é acionado. A regra
> foi conferida no código dessa branch (arquivos citados abaixo); o que
> muda em relação ao rascunho e o que do backup **não** é reaproveitado está
> declarado no fim deste documento e no design.

## Decisões fechadas (Carlos, 2026-12-31)

| # | Decisão | Escolha |
|---|---|---|
| 1 | Provedor | **Twilio** (WhatsApp+SMS+voz) + **Gmail SMTP** (e-mail), como `docs/Arquitetura.md` §10 já desenha |
| 2+7 | Horário e heartbeat | **Regra do `backup-original`** (abaixo): detecção 20h50 de Brasília, 48h sem check-in, heartbeat das últimas 24h suspende, janela de graça de 6h |
| 3 | Repetir nos dias seguintes | **Uma vez por episódio**; repete só se nenhum canal entregou |
| 4 | Avisar o contato quando voltar | **Sim**, uma vez, pelos canais que funcionaram |
| 5 | Textos | Aprovados literalmente (RF-706) |
| 6 | Ligação de voz | **Só se e-mail, WhatsApp e SMS falharem os três**; TTS lendo duas vezes; até 2 tentativas espaçadas |
| 7 | Canais do aviso da camada 2 (RF-702.3) | **E-mail + WhatsApp** ao próprio usuário (fechada na aprovação final, 2026-12-31 19:21 -03) |

## A regra reaproveitada do `backup-original` (conferida no código)

Fonte: `src/ProvaVida.Application/UseCases/VerificarInatividade/VerificarInatividadeUseCase.cs`,
`src/ProvaVida.Infrastructure/Jobs/DispararAlertaJob.cs`,
`src/ProvaVida.Domain/Entities/NotificacaoEmergencia.cs` e o registro de
jobs em `src/ProvaVida.Api/Program.cs` da branch `backup-original`:

1. **Detecção diária às 23h50 UTC = 20h50 America/Sao_Paulo**: usuários há
   **48h sem check-in** (`HorasInatividade = 48`), incluindo quem nunca fez
   check-in.
2. **Camada 1 — heartbeat:** sinal do aparelho nas últimas **24h**
   (`HorasHeartbeat = 24`) **suspende** o alerta (status `heartbeat_ativo`).
3. **Camada 2 — aviso + janela de graça:** sem heartbeat recente, o servidor
   avisa o **próprio usuário** e abre janela de **6h**
   (`HorasJanelaGraca = 6`, status `aguardando_resposta`).
4. **Disparo:** job periódico verifica janelas expiradas; **só check-in
   dentro da janela cancela** (heartbeat não basta nessa etapa — comentário
   explícito no código do backup); senão dispara e-mail+WhatsApp+SMS ao
   contato de emergência (status `disparado`), sem reenviar no mesmo ciclo.

Adaptações declaradas para a base atual (a regra é a mesma; o terreno mudou):

- **48h por data, não por hora do check-in:** hoje `checkins.data` é a data
  local do aparelho (sem hora do check-in; `criado_em` é quando chegou ao
  servidor). Elegível na detecção das 20h50 = último check-in conhecido com
  data **até anteontem** (sem check-in ontem nem hoje), ou conta criada há
  48h+ sem nenhum check-in. Na prática o acionamento cai entre ~48h e ~72h
  depois do último check-in, conforme a hora em que ele foi feito — limite
  declarado, coerente com a noção de dia do resto do produto.
- **Ligação vira fallback de verdade:** no backup a voz disparava sempre,
  junto com os outros três canais. Pela decisão 6, agora ela só entra se os
  três falharem. Isso é mudança deliberada, não reaproveitamento.
- **Sem Hangfire:** a API atual não tem Hangfire; reaproveitar a regra não
  obriga reaproveitar a biblioteca. Design usa `BackgroundService` próprio
  (justificativa no design).
- **Camada 2 sem push:** nos docs do backup o aviso ao usuário era push; no
  código era e-mail + WhatsApp/SMS/voz para o telefone do próprio usuário.
  Hoje não há push de servidor (Fase 6 é lembrete local no aparelho), mas o
  usuário tem e-mail e WhatsApp cadastrados (`usuarios.email/whatsapp`) —
  canal real existe; Carlos fechou em **e-mail + WhatsApp** (RF-702.3).

## Como Fase 6 e Fase 7 se complementam (sem duplicar)

Exemplo: último check-in segunda.

- Terça 20h e quarta 20h/21h: **lembretes locais** no aparelho (Fase 6) —
  funcionam mesmo sem internet, não funcionam com celular desligado/app
  parado à força.
- Quarta 20h50: **detecção do servidor** (esta fase). Se houve heartbeat nas
  últimas 24h, suspende e reavalia no dia seguinte. Se não houve, avisa o
  usuário (camada 2) e abre a janela de 6h.
- Quinta ~02h50–03h: janela expirada sem check-in → **aciona o contato**.

Ou seja: o aparelho tenta primeiro (barato, local); o servidor é a rede de
segurança quando o aparelho não pode ou a pessoa não responde. O aviso da
camada 2 pode coincidir em horário com o lembrete local das 21h de quarta —
são canais diferentes (notificação no aparelho × e-mail/WhatsApp) dizendo a
mesma coisa com urgência maior ("seu contato será avisado em 6h"); declarado
como reforço intencional, não duplicidade acidental. O texto da camada 2
deixa isso explícito.

## Definições

- **D** = data do último check-in **conhecido pelo servidor** (maior
  `checkins.data`); sem nenhum check-in, D = data de criação da conta.
  Check-in offline ainda não sincronizado não move o D do servidor.
- **Episódio** = período contínuo sem check-in depois de D, identificado por
  `(usuario_id, D)`. Check-in novo fecha o episódio; sumir de novo é outro
  episódio. É a chave da idempotência (RF-704).
- **Estados do episódio** (nomes do backup): `heartbeat_ativo` (suspenso),
  `aguardando_resposta` (janela de graça aberta), `cancelado` (check-in na
  janela), `disparado` (contato acionado).

## Requirements

### RF-701 — Detecção diária e elegibilidade (48h)

**User Story:** Como contato de emergência, quero ser avisado quando a pessoa
passar do limite sem dar sinal, para poder procurá-la.

#### Acceptance Criteria

1. WHEN chega a detecção diária (20h50 America/Sao_Paulo) e o usuário está
   sem check-in conhecido ontem e hoje (D até anteontem) THEN o episódio
   SHALL entrar em avaliação (camadas 1–2, RF-702)
2. WHEN o usuário nunca fez check-in e a conta tem 48h ou mais THEN o mesmo
   SHALL valer, com D = data de criação da conta
3. WHEN há check-in conhecido ontem ou hoje THEN nenhum episódio SHALL ser
   aberto nem avaliado
4. **Risco de falso alarme (declarado):** check-in feito offline e não
   sincronizado não é conhecido do servidor. Aparelho sem internet por 2+
   dias com check-in offline diário **aciona o contato mesmo assim** — o
   servidor não distingue "sem internet" de "sem a pessoa", e errar avisando
   é melhor que errar calando. Mitigações: camada 1 (heartbeat exige
   internet, então aparelho offline não suspende — o falso alarme continua
   possível), texto honesto (RF-706) e aviso de retorno (RF-705) desfazendo
   o susto quando o sync chegar.
5. WHEN a conta foi excluída THEN nenhum episódio/acionamento SHALL ocorrer
   (cascade apaga checkins e notificações junto)
6. WHEN a API estava fora do ar no horário da detecção THEN ao voltar ela
   SHALL rodar a detecção do dia (janela de recuperação, design) — episódio
   não se perde por reinício/deploy

### RF-702 — As três camadas

#### Acceptance Criteria

1. **Camada 1:** WHEN há heartbeat nas últimas 24h THEN o episódio SHALL
   ficar `heartbeat_ativo` (suspenso), sem aviso ao usuário nem ao contato,
   e SHALL ser reavaliado na detecção do dia seguinte — heartbeat parando de
   vir faz o episódio andar para a camada 2 no dia seguinte. *Leitura
   declarada:* no backup, o registro `heartbeat_ativo` bloqueava reavaliação
   por 48h; aqui a reavaliação é diária, para não atrasar 2 dias um episódio
   em que o aparelho morreu logo depois do último heartbeat.
2. **Camada 2:** WHEN não há heartbeat nas últimas 24h THEN o servidor SHALL
   avisar o **próprio usuário** de que o contato de emergência será acionado
   em 6h se não houver check-in, registrar o episódio como
   `aguardando_resposta` com o fim da janela, e não avisar de novo no mesmo
   episódio
3. **Canais do aviso da camada 2 (decisão 7, Carlos 2026-12-31):** o aviso
   ao próprio usuário SHALL ir por **e-mail + WhatsApp** (os dois cadastrados
   do usuário; não há push de servidor). Sem SMS nem ligação para o próprio
   usuário — custam e assustam sem ganho claro, e o lembrete local da Fase 6
   já tocou no aparelho.
4. **Cancelamento na janela:** WHEN chega check-in do usuário dentro da
   janela de 6h THEN o episódio SHALL ser `cancelado` e o contato NÃO SHALL
   ser acionado. Heartbeat dentro da janela **não** cancela (regra do
   backup: só check-in confirma a pessoa).
5. **Camada 3:** WHEN a janela expira sem check-in THEN o servidor SHALL
   acionar o contato de emergência (RF-703) e marcar o episódio `disparado`

### RF-703 — Acionamento do contato: canais em paralelo e fallback

#### Acceptance Criteria

1. WHEN o acionamento dispara THEN e-mail (Gmail SMTP), WhatsApp (Twilio) e
   SMS (Twilio) SHALL ser enviados **em paralelo** ao contato, cada um com o
   texto aprovado do seu canal (RF-706)
2. WHEN **os três** falham (erro do provedor, destino inválido, timeout,
   canal desativado por falta de credencial) THEN o servidor SHALL ligar
   para o WhatsApp do contato (Twilio voz), TTS lendo a mensagem duas vezes,
   até **2 tentativas espaçadas** (sugerido 30 min) se não atender; caixa
   postal conta como não atendida para a segunda tentativa, podendo deixar a
   mensagem nela
3. WHEN ao menos um canal confirma envio THEN nenhuma ligação SHALL ser
   feita. *Leitura declarada:* "confirmar" = provedor aceitou a mensagem,
   não a pessoa leu (esperar leitura exigiria webhook de status e atrasaria
   a ligação em horas)
4. WHEN um canal falha e os outros não THEN a falha fica registrada
   (RF-704) e nenhum reenvio SHALL ocorrer fora do fallback — repetir por
   outro canal só assusta o contato duas vezes
5. WHEN o contato não tem WhatsApp no aparelho THEN esse canal falha, os
   demais seguem, e a ligação usa o mesmo número

### RF-704 — Uma vez por episódio, idempotência e registro

#### Acceptance Criteria

1. WHEN o contato já foi acionado num episódio com ao menos um canal
   entregue THEN nenhum novo acionamento SHALL ocorrer pelo mesmo episódio
   (decisão 3), mesmo com o worker rodando de novo, API reiniciando ou
   deploy no meio
2. WHEN **nenhum** canal entregou (incluindo as 2 tentativas de ligação)
   THEN o servidor SHALL tentar de novo na detecção do dia seguinte, até
   entregar ao menos um canal ou o usuário fazer check-in — contato
   inalcançável num dia pode estar alcançável no outro
3. A trava de idempotência SHALL ser a unicidade no banco por episódio
   (design), não a memória do processo; cair no meio de um acionamento e
   voltar SHALL completar só o que falta, sem reenviar canal já registrado
   como enviado
4. WHEN qualquer tentativa acontece (aviso da camada 2, cada canal do
   acionamento, cada ligação, cada repetição, aviso de retorno) THEN SHALL
   ficar registrada: usuário, episódio (D), tipo, canal, destino, instante,
   resultado, id do provedor quando houver, motivo da falha quando houver —
   base do histórico da Fase 8, sem depender de log
5. O registro SHALL NOT guardar o corpo integral da mensagem — template +
   parâmetros reconstroem o texto (minimização de dado de terceiro)

### RF-705 — Aviso de retorno (usuário voltou)

#### Acceptance Criteria

1. WHEN chega check-in do usuário depois de o contato ter sido acionado num
   episódio THEN o servidor SHALL enviar ao contato o aviso de retorno
   (RF-706), **uma única vez** por episódio
2. WHEN nenhum acionamento tinha ocorrido THEN nenhum aviso de retorno SHALL
   ser enviado — check-in normal não gera mensagem para o contato
3. O aviso SHALL usar só os canais que confirmaram envio no acionamento

### RF-706 — Textos aprovados (Carlos, 2026-12-31, literais)

- **WhatsApp/SMS ao contato:** "ProvaVida: {nome} não faz check-in há mais
  de 48 horas e não respondeu aos lembretes do aplicativo. Você é o contato
  de emergência dele(a). Por favor, tente falar com {nome} ou verificar se
  está tudo bem."
- **E-mail ao contato:** assunto "ProvaVida — {nome} está há mais de 48
  horas sem fazer check-in"; corpo explicando o que é o ProvaVida, desde
  quando não chega check-in ao servidor (data de D), e pedindo
  contato/verificação.
- **Aviso de retorno:** "ProvaVida: {nome} voltou a fazer check-in hoje
  ({data}). Obrigado por estar por perto."
- **Ligação (TTS, lida duas vezes):** mesma mensagem curta do WhatsApp/SMS,
  adaptada para voz ("Aqui é o ProvaVida, aplicativo de prova de vida.
  {nome} não faz check-in há mais de 48 horas e você é o contato de
  emergência dele(a). Por favor, tente falar com {nome} ou verificar se
  está tudo bem."), sem pedir dado nenhum e sem menu — ligação pedindo tecla
  parece golpe. *Adaptação declarada a partir do texto aprovado.*
- **Aviso da camada 2 ao usuário** (e-mail + WhatsApp, RF-702.3; texto
  proposto no spec aprovado): assunto/mensagem "ProvaVida: não recebemos seu
  check-in há mais de 48 horas. Se você está bem, abra o aplicativo e faça
  seu check-in. Se não fizer em 6 horas, avisaremos seu contato de
  emergência."
- Nota de tom: a mensagem fala de uma pessoa possivelmente em emergência
  para um terceiro que talvez nunca tenha ouvido falar do app. Nada de
  linguagem de cobrança ou marketing; quem somos, o fato, o pedido.

### RF-707 — Contato desatualizado e dados inválidos

1. WHEN e-mail/WhatsApp do contato é inválido para o provedor THEN aquele
   canal falha, fica registrado, e os demais seguem (RF-703.4)
2. O sistema SHALL NOT adivinhar/corrigir dado do contato nem procurar outro
   destino — quem mantém o contato é o usuário, no perfil (Fase 5)
3. WHEN o usuário altera o contato no meio de um episódio THEN a próxima
   tentativa (repetição do RF-704.2, aviso de retorno) SHALL usar os dados
   novos

### RF-708 — Segredos, custo e modo desativado

1. Credenciais (Twilio, Gmail) SHALL viver só em variável de ambiente na VM
   (`/etc/provavida/env`, padrão da Arquitetura §10), nunca no repositório,
   nunca em log. Contratar conta e cadastrar credencial é passo do Carlos,
   fora do código — nenhuma task contrata nada
2. WHEN a credencial de um canal não está configurada THEN o canal SHALL
   ficar desativado sem derrubar a API nem os outros canais, registrando que
   pulou por falta de configuração — permite subir a fase por partes
3. Custo real por acionamento (estimativa a confirmar na contratação: SMS e
   WhatsApp na casa de dezenas de centavos, voz por minuto; acionamento
   completo abaixo de R$ 1 no volume atual). O desenho evita gasto inútil:
   uma vez por episódio, sem reenvio de canal confirmado, sem mensagem para
   conta excluída, ligação só no fallback
4. Nenhum teste automatizado SHALL enviar mensagem real nem gastar crédito —
   canais atrás de interfaces com fakes (design)
5. WhatsApp iniciado pela empresa fora da janela de 24h exige **template
   aprovado pela Meta** e número registrado no WhatsApp Business — não é só
   ligar a API; a aprovação pode levar dias e é pré-requisito da task 7.2,
   a começar cedo

## O que muda em relação ao rascunho inicial deste spec

- Sai "D+3 às 09h de Brasília" como gatilho; entra a regra do backup:
  detecção diária 20h50, 48h sem check-in, heartbeat suspende, janela de
  graça de 6h, acionamento ~02h50–03h do dia seguinte à detecção.
- Heartbeat deixa de ser só informação na mensagem: ele **suspende** o
  episódio (camada 1), mas **não** cancela dentro da janela de graça.
- Entra o aviso ao próprio usuário (camada 2) antes de acionar o contato —
  o rascunho ia direto ao contato.
- Estados do episódio ganham nome e ciclo (`heartbeat_ativo` →
  `aguardando_resposta` → `cancelado`/`disparado`), reaproveitados do backup.
- Todas as decisões foram fechadas (tabela no topo), incluindo os canais
  da camada 2 (RF-702.3: e-mail + WhatsApp), e o spec foi **aprovado por
  Carlos em 2026-12-31**.
- `docs/Cronograma.md` ajustado no mesmo commit: objetivo e item 7.5 não
  falam mais em "3º dia"/"D+3".

## Limites honestos (não são defeitos, são do desenho)

- **Falso alarme é possível** (RF-701.4): offline por 2+ dias com check-in
  offline aciona o contato; o aviso de retorno desfaz, mas o susto acontece.
- **Heartbeat suspende:** celular ligado e com rede, com a pessoa incapaz de
  fazer check-in, mantém o episódio suspenso enquanto o heartbeat vier —
  é a regra que o Carlos escolheu reaproveitar do backup, com esse preço
  declarado. O que destrava é o heartbeat parar (bateria, rede) ou o
  check-in voltar.
- **Acionamento de madrugada** (~02h50–03h): consequência direta da regra
  (detecção 20h50 + janela de 6h). Mensagem chega de madrugada; ligação só
  acontece se os três canais falharem.
- **Contato desatualizado não tem conserto automático** (RF-707); três canais
  em paralelo reduzem, não eliminam.
- **Provedor fora do ar / saldo zerado** derruba canal igual a número
  errado: fica registrado e a repetição do dia seguinte tenta cobrir, mas
  conta sem saldo é falha silenciosa até alguém olhar o histórico (Fase 8).
- **O servidor não sabe se o contato agiu.** Entrega confirmada não é pessoa
  avisada, e pessoa avisada não é socorro prestado. O ProvaVida avisa; quem
  resolve é gente.
- **VM única** (951 MB): se a VM cair por dias, detecção e acionamento
  atrasam junto; a janela de recuperação cobre horas, não dias.
