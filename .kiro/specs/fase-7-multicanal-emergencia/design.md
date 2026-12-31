# Design Document

> Decisões fechadas com Carlos em 2026-12-31 (tabela no requirements).
> Resumo: primeiro worker da API, rodando a regra reaproveitada do
> `backup-original` — detecção diária 20h50 America/Sao_Paulo de quem está
> há 48h sem check-in, heartbeat das últimas 24h suspende, aviso ao usuário
> com janela de graça de 6h, e só então e-mail (Gmail SMTP) + WhatsApp/SMS
> (Twilio) em paralelo ao contato, ligação Twilio só se os três falharem.
> Tudo registrado numa tabela nova (V006) cuja unicidade por episódio é a
> trava de idempotência. Sem credencial, o canal fica desativado e a API
> sobe normal (RF-708.2). Única pendência: canais do aviso da camada 2
> (RF-702.3) — o desenho abaixo assume a recomendação (e-mail + WhatsApp)
> e muda numa linha se Carlos escolher diferente.

## Visão geral

```
NotificacaoMulticanalEmergenciaWorker (Api.Infrastructure, BackgroundService)
  acorda para: detecção diária 20h50 SP | janela de graça expirada |
               2ª tentativa de ligação vencida | recuperação ao subir
        │
        ▼
Serviço de episódios (Api.Application)
  detecção: 48h sem check-in → heartbeat 24h? suspende : avisa usuário + janela 6h
  expiração: check-in na janela? cancela : aciona contato
        │
        ├──► IEmailEmergenciaService ──────► Gmail SMTP          [7.1]
        ├──► IWhatsAppEmergenciaService ───► Twilio WhatsApp     [7.2]
        ├──► ISmsEmergenciaService ────────► Twilio SMS          [7.3]
        └──► (só se os três falharem)
             ILigacaoEmergenciaService ────► Twilio voz (TTS ×2) [7.4]
        │
        ▼
notificacoes_emergencia (V006): linha de estado do episódio +
uma linha por tentativa; unicidade por episódio é a trava
```

As interfaces servem aos dois destinatários (usuário na camada 2, contato no
acionamento/retorno): o que muda é destino + template, não o canal.

## O que do `backup-original` NÃO é reaproveitado (e por quê)

- **Hangfire:** o backup agendava com Hangfire (cron `50 23 * * *` UTC para
  detecção, `0 * * * *` para disparo, dashboard com basic auth). A API atual
  não tem Hangfire; trazê-lo seria dependência nova + tabelas próprias +
  dashboard para proteger, numa VM de 951 MB, para agendar três coisas que um
  `BackgroundService` com relógio injetado faz: detecção diária, expiração de
  janela e retry de ligação. **Decisão de design: `BackgroundService`
  próprio**, sem biblioteca nova. O que se perde (dashboard de jobs) a Fase 8
  cobre pelo histórico no banco. Se um dia houver muitos jobs, revisitar.
- **Voz sempre:** no backup a ligação disparava junto com os outros canais;
  pela decisão 6 ela é só fallback (RF-703.2).
- **Aviso ao usuário em 4 canais:** o backup mandava e-mail+WhatsApp+SMS+
  ligação ao próprio usuário. Aqui os canais são a pendência do RF-702.3,
  com recomendação e-mail+WhatsApp.
- **Bloqueio de 48h após `heartbeat_ativo`:** no backup, qualquer registro
  ativo nas últimas 48h tirava o usuário da detecção — inclusive um
  `heartbeat_ativo`, atrasando a reavaliação em ~2 dias. Aqui episódio
  suspenso é reavaliado **todo dia** (RF-702.1): heartbeat que para de vir
  anda para a camada 2 no dia seguinte, não dois dias depois.
- **Textos do backup:** substituídos pelos textos aprovados (RF-706).
- **Schema do backup** (`status/canal/data_disparo/janela_expira_em` numa
  linha por evento, canal composto tipo `email+whatsapp`): substituído pelo
  desenho abaixo — estado do episódio separado das tentativas por canal,
  porque idempotência por canal, repetição só-se-tudo-falhou e aviso de
  retorno pelos canais que funcionaram precisam dessa granularidade.

## Worker agendado (primeiro da API)

- `NotificacaoMulticanalEmergenciaWorker : BackgroundService` em
  `Api.Infrastructure`, `AddHostedService` no `Program.cs`. Os workers
  mobile (Sync/Heartbeat) são o padrão de estilo; aqui o ciclo não é fixo:
  o worker calcula o **próximo evento** — próxima detecção 20h50 SP, menor
  `janela_expira_em` de episódio `aguardando_resposta`, menor
  `proxima_tentativa_em` de ligação pendente — e dorme até lá (`Task.Delay`
  com relógio injetado, teto de 1h por dormida para não perder evento criado
  enquanto dormia). VM de 951 MB agradece: acordar, consultar, enviar,
  dormir.
- **Fuso:** `America/Sao_Paulo` fixo para a detecção (20h50 SP = 23h50 UTC,
  o mesmo instante do cron do backup), via
  `TimeZoneInfo.FindSystemTimeZoneById` (ID IANA funciona no Linux da VM;
  declarar fallback em ambiente Windows de teste). Janelas e retries são
  instantes absolutos (`TIMESTAMP WITH TIME ZONE`), sem fuso.
- **Recuperação ao subir:** ao iniciar, o worker roda um ciclo completo
  (detecção se a de hoje ainda não rodou, janelas expiradas, retries
  vencidos) antes de dormir — deploy/reinício não pula episódio (RF-701.6).
  A idempotência no banco torna esse ciclo extra inofensivo.
- **Escopo por ciclo:** cada ciclo cria `IServiceScope` e resolve serviços
  scoped de dentro dele (worker é singleton; repositórios são scoped). Nada
  de capturar `DbConnection` no construtor.
- **Uma instância só** na VM: sem eleição de líder nem lock distribuído; a
  proteção contra duplicidade é a unicidade no banco, que também cobre
  sobreposição de ciclos e um futuro segundo processo.
- Falha num usuário não derruba o ciclo dos outros: exceção por usuário é
  registrada e o ciclo segue; falha do ciclo inteiro é registrada e o
  próximo evento continua agendado.

## Detecção e elegibilidade (consulta)

Uma consulta na detecção traz, por usuário candidato: D (maior
`checkins.data`, ou data de `criado_em` se nunca fez check-in), nome, e-mail
e WhatsApp do usuário, dados do contato, instante do último heartbeat e o
estado atual do episódio `(usuario_id, D)` se existir.

- Candidato: D até anteontem (data de hoje em America/Sao_Paulo menos 2) ou
  conta criada há 48h+ sem check-in; conta excluída não aparece (cascade).
- Episódio já `disparado` com canal entregue → fora (RF-704.1). Episódio
  `disparado` sem nenhum canal entregue → entra de novo para repetição
  (RF-704.2). Episódio `aguardando_resposta` → quem trata é a expiração da
  janela, não a detecção. Episódio `heartbeat_ativo` → reavalia camada 1.
- Sem paginação nesta fase (volume de usuários, não milhões); declarar se
  crescer. Sem N+1: a consulta já traz usuário + contato + heartbeat.

## Tabela de notificações (migration V006)

Próximo número livre confirmado na base: migrations da API até V005.
Nome: `V006__criar_tabela_notificacoes_emergencia.sql`.

```sql
CREATE TABLE IF NOT EXISTS notificacoes_emergencia (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    data_ultimo_checkin DATE NOT NULL,        -- o D do episódio
    tipo VARCHAR(20) NOT NULL,  -- 'episodio' | 'aviso_usuario' |
                                -- 'acionamento' | 'retorno'
    canal VARCHAR(20) NOT NULL, -- 'nenhum' (episodio) | 'email' |
                                -- 'whatsapp' | 'sms' | 'ligacao'
    tentativa INT NOT NULL DEFAULT 1,
    destino VARCHAR(200) NULL,  -- e-mail/telefone; NULL na linha de estado
    status VARCHAR(30) NOT NULL,
        -- episodio: 'heartbeat_ativo' | 'aguardando_resposta' |
        --           'cancelado' | 'disparado'
        -- tentativa: 'tentando' | 'enviado' | 'falhou' | 'desativado'
    janela_expira_em TIMESTAMP WITH TIME ZONE NULL,     -- camada 2
    proxima_tentativa_em TIMESTAMP WITH TIME ZONE NULL, -- retry da ligação
    provedor_id VARCHAR(200) NULL,
    erro TEXT NULL,             -- motivo da falha, sem segredo
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    atualizado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_notificacao_episodio_tipo_canal_tentativa
        UNIQUE (usuario_id, data_ultimo_checkin, tipo, canal, tentativa)
);
CREATE INDEX IF NOT EXISTS idx_notificacoes_usuario_criado
    ON notificacoes_emergencia (usuario_id, criado_em);
CREATE INDEX IF NOT EXISTS idx_notificacoes_janela
    ON notificacoes_emergencia (janela_expira_em)
    WHERE tipo = 'episodio' AND status = 'aguardando_resposta';
```

- **Linha de estado** (`tipo='episodio'`, `canal='nenhum'`, `tentativa=1`):
  uma por episódio, carrega o estado da máquina
  (`heartbeat_ativo`/`aguardando_resposta`/`cancelado`/`disparado`),
  `janela_expira_em` e `proxima_tentativa_em`. Transições são `UPDATE` nela.
- **Linhas de tentativa** (`aviso_usuario`/`acionamento`/`retorno`, um canal
  cada): inseridas **antes** do envio com `status='tentando'` — a unicidade
  `(usuario_id, D, tipo, canal, tentativa)` é a trava (RF-704.3): se a
  inserção conflitar, aquele canal já foi tratado e não reenvia. Depois do
  envio, atualiza `status`/`provedor_id`/`erro`. Processo morto no meio
  deixa `'tentando'`, tratado como falha no ciclo seguinte (nunca duplicar
  vale mais que nunca atrasar). *Leitura declarada.*
- **Repetição (RF-704.2):** episódio `disparado` sem nenhuma tentativa
  `enviado` volta na detecção seguinte com `tentativa` incrementada nos
  canais — a unicidade permite a nova tentativa sem apagar o histórico.
- **Ligação:** `tentativa` 1 e 2 são as duas tentativas espaçadas do mesmo
  acionamento (RF-703.2), agendadas via `proxima_tentativa_em` na linha de
  estado; numa repetição do dia seguinte, a numeração continua (3, 4) —
  histórico completo, sem reaproveitar número.
- `ON DELETE CASCADE` como nas outras tabelas filhas (RF-701.5). Sem corpo
  da mensagem (RF-704.5): template versionado + parâmetros (nome, D)
  reconstroem o texto.

## Canais atrás de interfaces

Na `Api.Application`, uma interface por canal (interface ao lado do serviço
que a usa; implementação na Infrastructure):

- `IEmailEmergenciaService`, `IWhatsAppEmergenciaService`,
  `ISmsEmergenciaService`, `ILigacaoEmergenciaService` — método de envio com
  destino + parâmetros do template, devolvendo resultado tipado (enviado com
  id do provedor / falhou com motivo / desativado), sem lançar exceção para
  falha de provedor. Exceção é bug; falha de envio é dado.
- Implementações: **Gmail SMTP** (e-mail) e **Twilio** (WhatsApp/SMS/voz),
  decisão 1. SDK do provedor contido na Infrastructure; Application não
  conhece Twilio.
- **Modo desativado (RF-708.2):** sem credencial, o DI registra implementação
  que devolve `desativado` sem tocar a rede — mesmo padrão do agendador
  no-op da Fase 6. Canal desativado conta como falha para o fallback da
  ligação (RF-703.2) e para a repetição (RF-704.2), mas fica distinguível no
  histórico.
- **Paralelo de verdade:** os três envios do acionamento disparam juntos
  (`Task.WhenAll`), timeout próprio por canal (sugerido 30s). A ligação só é
  avaliada depois que os três terminam.
- Telefone: cadastro guarda WhatsApp com DDD, sem código do país (10–11
  dígitos). Twilio exige E.164 (`+55...`): normalização (prefixar `+55`)
  mora na implementação do canal, declarada e testada; número já com `+`
  passa direto. Vale para contato e para o usuário (camada 2).

## Templates

- Textos aprovados (RF-706) num lugar só (constantes na Application), com
  parâmetros nomeados: nome do usuário, data de D. O e-mail ao contato é o
  único texto longo (explica o app, desde quando não chega check-in, pede
  verificação); os demais são os textos curtos aprovados.
- WhatsApp fora da janela de 24h exige **template aprovado pela Meta** com
  variáveis posicionais — o texto aprovado lá e o do código têm que ser o
  mesmo; a task 7.2 registra nome/ID do template aprovado junto às
  constantes. O aviso da camada 2 por WhatsApp (se a pendência fechar
  assim) precisa do seu próprio template aprovado.
- Ligação: TTS do Twilio lê o texto de voz do RF-706 duas vezes; sem menu
  interativo.

## Configuração e segredos

- Variáveis de ambiente na VM via `/etc/provavida/env`, padrão atual
  (`DB_CONNECTION_STRING`, `JWT_SECRET`): `TWILIO_ACCOUNT_SID`,
  `TWILIO_AUTH_TOKEN`, `TWILIO_WHATSAPP_FROM`, `TWILIO_SMS_FROM`,
  `TWILIO_VOICE_FROM`, `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_USUARIO`,
  `EMAIL_SENHA` — nomes já documentados na Arquitetura §10.
- `appsettings.json` só ganha o que não é segredo: horário da detecção,
  horas de inatividade/heartbeat/janela (48/24/6, constantes da regra),
  timeouts, espaçamento da 2ª ligação. Credencial ausente = canal
  desativado, nunca erro de subida da API.
- Log nunca imprime credencial nem corpo de mensagem; destino mascarado é
  suficiente para depurar.

## Aviso de retorno

- Gatilho: check-in novo chegando ao servidor (endpoint de check-in e sync)
  para usuário com episódio `disparado` anterior e sem aviso de retorno
  ainda. Envio best-effort imediato fora do caminho crítico (nunca bloqueia
  nem falha o check-in), pelos canais que confirmaram no acionamento
  (RF-705.3), com a mesma unicidade (`tipo='retorno'`) garantindo uma vez só.
  Se o envio imediato falhar em tudo, o próximo ciclo do worker tenta de
  novo — a consulta de pendências inclui retorno devido. *Leitura declarada.*

## Testes

- **Nenhum envio real, nenhum crédito gasto** (RF-708.4): canais atrás de
  interface, testes com fakes que registram chamadas e devolvem
  sucesso/falha/desativado programados.
- Matriz principal no serviço de episódios, relógio injetado e datas
  determinísticas: elegível com D anteontem, não elegível com D ontem,
  nunca fez check-in (conta 48h+), heartbeat 24h suspende, heartbeat
  parando anda para camada 2 no dia seguinte, aviso da camada 2 uma vez só,
  check-in na janela cancela, heartbeat na janela **não** cancela, janela
  expirada aciona, três canais em paralelo, um canal falhando não liga,
  três falhando liga (2 tentativas espaçadas), já acionado não repete,
  tudo falhando repete no dia seguinte, retorno uma vez pelos canais que
  funcionaram, conta excluída fora, canal desativado registrado sem rede.
- Integração com banco (padrão dos testes de repositório atuais): unicidade
  por episódio segurando duplicidade, transição de estado, cascade.
- Worker: cálculo do próximo evento e recuperação ao subir com relógio
  falso; o `BackgroundService` em si é casca fina sobre o serviço.
- O que teste automatizado não prova: Twilio aceitando de verdade, template
  do WhatsApp aprovado, ligação atendida, e-mail caindo em spam. Isso é o
  teste real controlado da task 7.7, com o próprio Carlos como contato,
  antes de qualquer terceiro receber mensagem.
