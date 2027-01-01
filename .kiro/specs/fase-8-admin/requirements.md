# Requirements Document

> **Status: APROVADO por Carlos em 2027-01-01** (decisões revisadas uma
> a uma, 16:28–16:29 -03; ver "Decisões fechadas" no fim). Na decisão 5
> ele pediu gráficos históricos além da recomendação — incluídos no
> RF-808.
>
> Base: `dev-refatoracao` (`1208476`, Fases 0–7 mergeadas; PR #339 da
> Fase 7 mergeado por Carlos em 2027-01-01).
>
> Contexto que manda no desenho: projeto **pessoal**, sem usuários reais
> ainda, VM Oracle de 951 MB dividida com LicenseManager e Minecraft. O
> Admin é ferramenta de operação do próprio Carlos — não é produto
> multi-tenant, não tem cliente, não precisa de papéis elaborados.

## O que a 8.1 já entregou (não reespecificado aqui)

Conferido no código da base:

- Três projetos em `src/Admin/`: `ProvaVida.Admin.Application`,
  `ProvaVida.Admin.Infrastructure` e `ProvaVida.Admin.Web` (Blazor
  Server), mais `tests/Admin/ProvaVida.Admin.Tests`. Todos compilam e
  testam no CI (Build & Test inclui Admin).
- **Basic Auth** (`BasicAuthMiddleware`): credencial única vinda das
  variáveis de ambiente `ADMIN_USUARIO`/`ADMIN_SENHA`; sem elas, acesso
  bloqueado. Paths de infraestrutura do Blazor (`/_framework`, `/_blazor`
  etc.) passam sem auth para não quebrar o SignalR.
- **Só localhost, porta 5019** (`UseUrls("http://localhost:5019")`), sem
  HTTPS/HSTS — desenho de acesso exclusivo via SSH tunnel, como
  `docs/Arquitetura.md` já previa ("Auth Admin: HTTP Basic Auth, acesso
  via SSH Tunnel", credencial única, sem compartilhar autenticação com
  os usuários do app).
- **Conexão PostgreSQL direta** (`AdminConnectionFactory`,
  `DB_CONNECTION_STRING` do ambiente) com Dapper, sem passar pela API.
- **Métricas já consultáveis** (`IAdminMetricasQueryService` +
  `MetricasAdminDto`, com testes unitários e de integração): total de
  usuários, novos nos últimos 7 dias, usuários com check-in hoje,
  usuários sem check-in há 2 dias. SQL agregado direto no banco.
- **O que ainda é template**: a Home diz "Em construção.", o menu é o do
  template Blazor (Home/Counter/Weather) e as páginas Counter/Weather
  são as de exemplo. Nenhuma tela real existe — é isso que as tasks
  8.2–8.6 constroem.

## Escopo restante (cronograma 8.2–8.7)

| # | Entrega do cronograma | RF |
|---|---|---|
| 8.2 | Dashboard usuários — lista de cadastrados e com check-in atrasado; Home com métricas e gráficos históricos | RF-801, RF-802, RF-808 |
| 8.3 | Dashboard notificações — histórico (usuário e emergência) | RF-803 |
| 8.4 | Dashboard check-ins — histórico por usuário | RF-804 |
| 8.5 | Testes de envio — disparo manual e-mail/WhatsApp/SMS/ligação | RF-805 |
| 8.6 | Controle de backup — interface para backup do PostgreSQL | RF-806 |
| 8.7 | Testes — cobertura das queries e lógicas do painel | RF-807 |

Fora de escopo declarado: tela no app MAUI, endpoint público novo,
gestão de usuários do app pelo Admin (criar/editar/excluir conta é da
Fase 5, pelo próprio usuário), qualquer coisa multi-admin.

### RF-801 — Acesso: quem entra e como

#### Acceptance Criteria

1. WHEN qualquer rota do Admin é acessada sem credencial válida THEN o
   acesso SHALL ser negado (401), como a 8.1 já faz — nenhuma tela
   nova pode nascer fora do Basic Auth
2. WHEN `ADMIN_USUARIO`/`ADMIN_SENHA` não estão configuradas THEN o
   Admin SHALL continuar inacessível (fechado por padrão), nunca abrir
   sem senha
3. O Admin SHALL continuar ouvindo só em localhost (SSH tunnel) —
   expor na internet é decisão separada, fora desta fase
   (decisões 1 e 3, fechadas)
4. Credencial SHALL viver só em variável de ambiente na VM, nunca no
   repo nem em log (mesma regra RF-708 da Fase 7)

### RF-802 — Dashboard usuários (8.2)

#### Acceptance Criteria

1. WHEN o admin abre a tela de usuários THEN SHALL ver a lista de
   cadastrados com, no mínimo: nome, e-mail, data de cadastro, último
   check-in conhecido pelo servidor (data), último heartbeat e estado
   do episódio de emergência atual, se houver
2. Usuários com check-in atrasado (sem check-in ontem nem hoje — o
   mesmo critério de elegibilidade da Fase 7) SHALL ser destacáveis por
   filtro/ordenação, sem precisar caçar na lista
3. A lista SHALL ser paginada com teto de linhas (protege a VM de
   951 MB, mesmo espírito do limite 200/500 da 7.6) e busca por nome ou
   e-mail
4. Dado pessoal além do necessário SHALL seguir a decisão 4 fechada:
   lista mascarada, detalhe do usuário com contato de emergência
   integral

### RF-803 — Dashboard notificações (8.3)

#### Acceptance Criteria

1. WHEN o admin abre a tela de notificações THEN SHALL ver o histórico
   da Fase 7 (episódios e tentativas: aviso ao usuário, acionamento ao
   contato, retorno) com usuário, D do episódio, tipo, canal, tentativa,
   status, quando, id do provedor e erro sem segredo — reaproveitando a
   leitura da 7.6 (`IHistoricoNotificacoesEmergenciaRepository`), que foi
   declarada base deste dashboard
2. Filtros combináveis SHALL existir: usuário, período, estado do
   episódio (os mesmos da 7.6), mais recentes primeiro, paginado
3. Destino SHALL aparecer mascarado, como a 7.6 já devolve — o destino
   integral não sai do banco para a tela de lista — integral só no
   detalhe do usuário (decisão 4 fechada)
4. Corpo de mensagem SHALL não existir na tela (não existe no banco,
   RF-704.5 da Fase 7)

### RF-804 — Dashboard check-ins (8.4)

#### Acceptance Criteria

1. WHEN o admin abre um usuário THEN SHALL ver o histórico de check-ins
   dele (data local do aparelho e quando chegou ao servidor), mais
   recentes primeiro, paginado
2. Heartbeats recentes do usuário SHALL ser visíveis ao menos como
   "último sinal do aparelho", para distinguir "pessoa sumiu" de
   "celular desligado" ao olhar um episódio
3. Nenhuma localização SHALL ser exibida nesta fase, mesmo o check-in
   guardando coordenada (`latitude`/`longitude` na V002) — decisão 4
   fechada

### RF-805 — Testes de envio (8.5)

#### Acceptance Criteria

1. WHEN o admin dispara um teste THEN SHALL poder enviar, um canal por
   vez, para um destino que ele mesmo digita (e-mail, WhatsApp, SMS ou
   ligação), usando os mesmos canais da Fase 7 — nunca um caminho
   paralelo de envio
2. O texto do teste SHALL se identificar como teste (nunca o texto de
   emergência literal, para não assustar ninguém nem poluir o
   histórico de episódios)
3. Canal desativado (sem credencial) SHALL aparecer como desativado na
   tela, com o nome das variáveis que faltam — o disparo não finge
   sucesso
4. Todo disparo manual SHALL ficar registrado (quando, canal, destino
   mascarado, resultado) fora da tabela de episódios, para não
   contaminar a máquina de estados da Fase 7 — onde registrar é leitura
   do design
5. Disparo SHALL exigir confirmação explícita na tela (destino visível
   antes de enviar), porque custa crédito e acorda gente de verdade

### RF-806 — Controle de backup (8.6)

#### Acceptance Criteria

1. WHEN o admin abre a tela de backup THEN SHALL ver quando foi o
   último backup conhecido, tamanho e onde está — se houver rotina de
   backup existente na VM, a tela mostra o estado dela; se não houver,
   declarar isso em vez de fingir
2. Disparar backup manual pela tela SHALL ser possível (decisão 2
   fechada autoriza testes de envio e backup), com o desenho seguro do
   design: comando fixo, sem entrada do usuário virando comando
3. Restaurar backup pela tela SHALL **não** existir nesta fase —
   restore é operação destrutiva feita à mão com roteiro, como o
   roteiro de backup/merge já preparado
4. Backup SHALL não ser baixável pela tela nesta fase (decisão 2
   fechada autoriza disparar e ver estado, não baixar)

### RF-807 — Testes e segurança do painel (8.7)

#### Acceptance Criteria

1. Queries novas SHALL ter testes de integração no padrão existente
   (`ProvaVida.Admin.Tests`, Testcontainers) e lógicas puras testes
   unitários; nenhum teste envia mensagem real nem gasta crédito
2. Basic Auth SHALL ter teste: sem credencial 401, credencial errada
   401, sem variáveis configuradas 401, credencial certa passa
3. Nenhuma tela SHALL vazar segredo, corpo de mensagem ou destino
   integral fora do detalhe do usuário (decisão 4 fechada)
4. Ação do admin que escreve ou envia (8.5, 8.6) SHALL ficar registrada
   com quando e o quê — auditoria simples, um admin só


### RF-808 — Métricas e gráficos históricos da Home (8.2)

Decisão 5 fechada, com o acréscimo pedido pelo Carlos: além das
métricas pontuais, gráficos históricos ("Quero gráficos históricos
também", 2027-01-01).

#### Acceptance Criteria

1. WHEN o admin abre a Home THEN SHALL ver as quatro métricas da 8.1
   (total de usuários, novos em 7 dias, check-in hoje, sem check-in há
   2 dias) mais episódios por estado atual (aguardando janela,
   acionados, suspensos por heartbeat) e entregas/falhas por canal nos
   últimos 7 dias
2. A Home SHALL mostrar gráficos de série diária derivados das tabelas
   existentes, sem tabela nova: check-ins por dia (`checkins.data`),
   novos usuários por dia (`usuarios.criado_em`), episódios abertos e
   acionamentos por dia (`notificacoes_emergencia`, `tipo='episodio'` e
   `tipo='acionamento'` por `criado_em`) e entregas/falhas por canal
   por dia (tentativas com `status='enviado'`/`'falhou'`)
3. Janela padrão SHALL ser 30 dias, com seleção de período na tela
   (7/30/90 dias); dia sem dado SHALL aparecer como zero na série,
   nunca sumir do eixo; o dia é o dia America/Sao_Paulo
4. Agregação SHALL ser feita no banco (contagem por dia), nunca
   trazendo linha a linha para a memória da VM de 951 MB; nenhuma
   tabela de snapshot diário nesta fase — as tabelas de origem já são
   o histórico (check-ins e notificações não são apagados; usuário
   excluído some da série de novos usuários, limite declarado)
5. Gráfico SHALL ser legível sem JavaScript pesado nem dependência
   nova pesada (desenho no design: SVG próprio renderizado no
   servidor), com valores conferíveis (eixo/rótulo ou tabela de apoio)
   — gráfico que não dá para conferir contra o banco não serve para
   operar

## Decisões fechadas (Carlos, 2027-01-01)

### Decisão 1 — Onde o Admin vive ✅

**Fechada: manter Blazor Server em localhost:5019 via SSH tunnel, sem
publicar.** Painel que enxerga dado de todo mundo não fica exposto na
internet; o túnel SSH é o cadeado.

### Decisão 2 — Admin só lê ou também age ✅

**Fechada: leitura + testes de envio (8.5) e backup (8.6), como o
cronograma pede. Agir sobre usuário/episódio (desativar usuário,
forçar verificação, cancelar episódio) fica fora do escopo** — mexe na
máquina de estados da Fase 7 e mereceria spec próprio.

### Decisão 3 — Como nasce o admin e se há 2FA ✅

**Fechada: credencial única em variável de ambiente
(`ADMIN_USUARIO`/`ADMIN_SENHA`), sem 2FA.** Com localhost+túnel, quem
chega na tela já passou pela chave SSH da VM — ela é o segundo fator
na prática. Reavaliar só se um dia publicar.

### Decisão 4 — O que o admin enxerga de dado pessoal ✅

**Fechada: listas sempre mascaradas; detalhe do usuário com contato de
emergência integral; localização de check-in não exibida nesta fase.**
Lista mascarada evita exposição à toa em print/log; detalhe integral é
a ferramenta de emergência — numa situação real, número mascarado não
serve para ligar.

### Decisão 5 — Métricas que importam no dashboard ✅

**Fechada: as quatro métricas da 8.1 + episódios por estado +
entregas/falhas por canal E gráficos históricos** — os gráficos foram
pedido explícito do Carlos além da recomendação ("Quero gráficos
históricos também"). Desenho no RF-808 e no design.

## Leituras declaradas (não são decisões do Carlos)

- "Check-in atrasado" usa o critério da Fase 7 (sem check-in ontem nem
  hoje na data local), não um número novo inventado para o painel.
- Fuso das telas: America/Sao_Paulo, com o instante UTC guardado como
  está — a métrica "check-in hoje" da 8.1 usa `CURRENT_DATE` do banco;
  se isso divergir do dia de Brasília, corrigir é parte da 8.2 e fica
  declarado lá.
- Paginação com teto em toda lista; nada de carregar tabela inteira na
  memória da VM de 951 MB.
