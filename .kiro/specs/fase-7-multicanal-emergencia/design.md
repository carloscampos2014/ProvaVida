# Design Document

> Rascunho para revisão do Carlos (2026-12-31). O desenho assume as
> recomendações das DECISÕES PENDENTES do requirements; se ele escolher
> diferente, este documento muda antes de qualquer código.
>
> Resumo: primeiro worker da API, acordando uma vez por dia no horário do
> acionamento, consultando quem está em D+3, disparando e-mail + WhatsApp +
> SMS em paralelo atrás de interfaces por canal, ligação como fallback, tudo
> registrado numa tabela nova (V006) cuja unicidade por episódio é a trava de
> idempotência. Sem provedor contratado, os canais ficam desativados e a API
> sobe normal (RF-708.2).

## Visão geral

```
NotificacaoMulticanalEmergenciaWorker (Api.Infrastructure, BackgroundService)
  acorda no horário do acionamento (America/Sao_Paulo) + janela de recuperação
        │
        ▼
Serviço de acionamento (Api.Application)
  elegíveis: D+3 sem check-in conhecido, sem acionamento no episódio
        │
        ├──► IEmailEmergenciaService ──────► SMTP (Gmail)        [7.1]
        ├──► IWhatsAppEmergenciaService ───► provedor WhatsApp   [7.2]
        ├──► ISmsEmergenciaService ────────► provedor SMS        [7.3]
        └──► (só se os três falharem)
             ILigacaoEmergenciaService ────► provedor de voz     [7.4]
        │
        ▼
notificacoes_emergencia (V006): uma linha por tentativa,
unicidade (usuario_id, data_ultimo_checkin, canal, tipo)
```

## Worker agendado (primeiro da API)

- `NotificacaoMulticanalEmergenciaWorker : BackgroundService` em
  `Api.Infrastructure` (onde a Arquitetura §9 já o coloca), registrado no
  `Program.cs` com `AddHostedService`. Os workers mobile existentes
  (Sync/Heartbeat) são o padrão de estilo, mas rodam em ciclo fixo; aqui o
  ciclo é **diário num horário**, então o worker calcula o próximo disparo e
  dorme até lá (`Task.Delay` com relógio injetado), em vez de acordar a cada
  minuto consultando o banco — VM de 951 MB agradece.
- **Fuso:** `America/Sao_Paulo` fixo (DECISÃO PENDENTE 2), via
  `TimeZoneInfo.FindSystemTimeZoneById` — no Linux da VM o ID IANA funciona;
  declarar fallback se o ambiente de teste for Windows.
- **Janela de recuperação:** ao subir, se o horário de hoje já passou e ainda
  é o mesmo dia (limite sugerido: até 23h), o worker roda o ciclo do dia uma
  vez — deploy ou reinício às 10h não pula o acionamento das 9h. Se a API
  voltar só no dia seguinte, o ciclo daquele dia roda normalmente e quem
  estava em D+3 ontem estará em D+4: **a elegibilidade é "D+3 ou mais sem
  acionamento no episódio"**, não "exatamente D+3", para episódio não se
  perder por um dia de VM fora do ar. *Leitura declarada, coerente com
  RF-703.2.*
- **Escopo por ciclo:** cada ciclo cria um `IServiceScope` e resolve
  repositórios/serviços scoped de dentro dele (o worker é singleton; os
  repositórios atuais são scoped). Nada de capturar `DbConnection` no
  construtor.
- **Uma instância só** na VM: não há eleição de líder nem lock distribuído. A
  proteção contra duplicidade é a unicidade no banco (abaixo), que também
  cobre sobreposição de ciclos e um futuro segundo processo.
- Falha num usuário não derruba o ciclo dos outros: exceção por usuário é
  registrada e o ciclo segue. Falha do ciclo inteiro é registrada e o próximo
  disparo continua agendado.

## Elegibilidade (consulta)

Uma consulta só, no repositório de notificações ou num repositório próprio de
leitura, trazendo quem acionar:

- Para cada usuário: D = `MAX(checkins.data)`, ou `criado_em` (data no fuso
  do acionamento) se não há check-in.
- Elegível se `hoje >= D + 3` **e** não existe acionamento registrado para o
  episódio `(usuario_id, D)` com ao menos um canal enviado — ou seja, quem já
  foi acionado não repete (RF-703.1), e quem falhou em tudo volta amanhã
  (RF-703.2).
- A consulta já traz nome do usuário e os três dados do contato, para o ciclo
  não fazer N+1. Volume esperado é pequeno (usuários, não milhões); sem
  paginação nesta fase, declarar se crescer.
- Heartbeat mais recente entra como coluna opcional do resultado, só para o
  parâmetro informativo do template (DECISÃO PENDENTE 7) — **não** filtra
  elegibilidade.

## Tabela de notificações (migration V006)

Próximo número livre confirmado na base: migrations da API vão até V005.
Nome sugerido: `V006__criar_tabela_notificacoes_emergencia.sql`.

```sql
CREATE TABLE IF NOT EXISTS notificacoes_emergencia (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id UUID NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    data_ultimo_checkin DATE NOT NULL,        -- o D do episódio
    tipo VARCHAR(20) NOT NULL,                -- 'acionamento' | 'retorno'
    canal VARCHAR(20) NOT NULL,               -- 'email' | 'whatsapp' | 'sms' | 'ligacao'
    destino VARCHAR(200) NOT NULL,            -- e-mail ou telefone do contato
    status VARCHAR(20) NOT NULL,              -- 'enviado' | 'falhou' | 'desativado'
    provedor_id VARCHAR(200) NULL,            -- id da mensagem no provedor
    erro TEXT NULL,                           -- motivo da falha, sem segredo
    criado_em TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_notificacao_episodio_canal
        UNIQUE (usuario_id, data_ultimo_checkin, tipo, canal)
);
```

- A unicidade `(usuario_id, data_ultimo_checkin, tipo, canal)` é a trava de
  idempotência (RF-704): antes de enviar num canal, o serviço **insere a
  linha**; se a inserção conflitar, aquele canal já foi tratado neste
  episódio e não reenvia. Depois do envio, atualiza `status`/`provedor_id`/
  `erro`. Cair no meio deixa linha registrada — ao voltar, canal com linha
  `enviado` não repete; canal com linha `falhou` só volta no ciclo do dia
  seguinte (RF-703.2), nunca em loop no mesmo ciclo.
  - Detalhe a fechar na implementação: linha inserida e processo morto antes
    do envio deixa um `status` provisório. Opções: status inicial
    `'tentando'` tratado como falha no ciclo seguinte, ou inserir já depois
    do envio aceitando janela de duplicidade de segundos. Recomendado:
    `'tentando'` + ciclo seguinte trata como falhou (nunca duplicar é mais
    importante que nunca atrasar).
- `ON DELETE CASCADE` como nas outras tabelas filhas: excluir a conta apaga
  o histórico junto (RF-701.5). Se um dia o histórico precisar sobreviver à
  exclusão por auditoria, é outra decisão — hoje o padrão do projeto é
  cascade.
- Sem corpo da mensagem na tabela (RF-705.3): template versionado no código +
  parâmetros (nome, D) reconstroem o texto.
- Índice por `(usuario_id, criado_em)` para o histórico da Fase 8; a
  unicidade já indexa o caminho do worker.

## Canais atrás de interfaces

Na `Api.Application`, uma interface por canal, no padrão do projeto
(interface ao lado do serviço que a usa; implementação na Infrastructure):

- `IEmailEmergenciaService`, `IWhatsAppEmergenciaService`,
  `ISmsEmergenciaService`, `ILigacaoEmergenciaService` — cada uma com um
  método de envio recebendo destino + parâmetros do template e devolvendo
  resultado tipado (enviado com id do provedor, ou falhou com motivo), sem
  lançar exceção para falha de provedor. Exceção é bug; falha de envio é
  dado.
- Implementações na `Api.Infrastructure` conforme a DECISÃO PENDENTE 1
  (recomendado: Twilio para WhatsApp/SMS/voz, SMTP Gmail para e-mail, como a
  Arquitetura §10 já nomeia). SDK do provedor fica contido na Infrastructure;
  Application não conhece Twilio.
- **Modo desativado (RF-708.2):** sem credencial configurada, o DI registra
  uma implementação que devolve `desativado` sem tentar rede — mesmo padrão
  do agendador no-op da Fase 6. É o que permite mergear a fase canal a canal
  e rodar em desenvolvimento sem gastar nada.
- **Paralelo de verdade:** os três envios do acionamento disparam juntos
  (`Task.WhenAll`), cada um com timeout próprio (sugerido: 30s) para provedor
  lento não segurar o ciclo. A ligação só é avaliada depois que os três
  terminam (RF-702.2).
- Telefone: o cadastro guarda WhatsApp com DDD, sem código do país
  (validação atual: 10–11 dígitos). Provedor internacional exige formato
  E.164 (`+55...`): a normalização (prefixar `+55`) mora na implementação do
  canal, declarada e testada — número já com `+` passa direto.

## Templates

- Textos num lugar só (`NotificacoesEmergenciaConstantes` ou templates por
  canal na Application), com parâmetros nomeados: nome do usuário, nome do
  contato, data do último check-in, último heartbeat opcional
  (DECISÃO PENDENTE 7). Textos finais são os da DECISÃO PENDENTE 5, aprovados
  pelo Carlos antes de implementar.
- WhatsApp fora da janela de 24h exige **template aprovado pela Meta** com
  variáveis posicionais — o texto aprovado lá e o texto no código têm que ser
  o mesmo; a task 7.2 registra o nome/ID do template aprovado junto às
  constantes.
- Ligação: TTS do provedor lê o texto da DECISÃO PENDENTE 6 duas vezes; sem
  menu interativo nesta fase.

## Configuração e segredos

- Variáveis de ambiente na VM via `/etc/provavida/env`, padrão atual
  (`DB_CONNECTION_STRING`, `JWT_SECRET`): `TWILIO_ACCOUNT_SID`,
  `TWILIO_AUTH_TOKEN`, `TWILIO_WHATSAPP_FROM`, `TWILIO_SMS_FROM`,
  `TWILIO_VOICE_FROM`, `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_USUARIO`,
  `EMAIL_SENHA` — nomes já documentados na Arquitetura §10. Se a decisão 1
  trocar de provedor, os nomes mudam junto, no mesmo commit do spec aprovado.
- `appsettings.json` só ganha o que não é segredo: horário do acionamento,
  timeouts, liga/desliga por canal. Credencial ausente = canal desativado
  (RF-708.2), nunca erro de subida da API.
- Log nunca imprime credencial nem corpo de mensagem com dado do contato além
  do necessário para depurar (destino mascarado é suficiente).

## Aviso de retorno (se a decisão 4 for sim)

- Gatilho: check-in novo chegando ao servidor (endpoint de check-in e sync
  push) para usuário com acionamento registrado no episódio anterior e sem
  aviso de retorno ainda. A checagem é uma consulta barata por check-in
  recebido; o envio em si pode ser imediato no próprio request (best-effort,
  nunca bloqueia o check-in) ou enfileirado para o próximo ciclo do worker —
  recomendado **best-effort imediato fora do caminho crítico**, com a mesma
  tabela/unicidade (`tipo='retorno'`) garantindo uma vez só.
- Se a decisão 4 for não, esta seção sai e a coluna `tipo` fica só com
  `'acionamento'` — manter a coluna mesmo assim custa nada e evita migration
  futura. *Leitura declarada.*

## Testes

- **Nenhum envio real, nenhum crédito gasto** (RF-708.4): canais atrás de
  interface, testes com fakes que registram chamadas e devolvem sucesso/
  falha programados.
- Matriz principal no serviço de acionamento, com relógio injetado e datas
  determinísticas: elegível em D+3, não elegível em D+2, check-in em D+1/D+2/
  D+3 cancela, nunca fez check-in (D = criação da conta), já acionado não
  repete, falhou tudo repete no dia seguinte, três canais em paralelo, um
  canal falhando não liga, três falhando liga, idempotência em dois ciclos,
  conta excluída fora, canal desativado registrado sem rede.
- Integração com banco (padrão dos testes de repositório atuais): unicidade
  por episódio segurando duplicidade, cascade na exclusão.
- Worker: teste do cálculo do próximo disparo e da janela de recuperação com
  relógio falso; o `BackgroundService` em si é casca fina sobre o serviço.
- O que teste automatizado não prova: provedor aceitando de verdade, template
  do WhatsApp aprovado, ligação atendida, e-mail caindo em spam. Isso é o
  teste real controlado da task 7.7, com o próprio Carlos como contato,
  antes de qualquer terceiro receber mensagem.
