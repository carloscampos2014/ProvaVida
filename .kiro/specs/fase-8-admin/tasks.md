# Tasks — Fase 8: Painel Admin

> Numeração do `docs/Cronograma.md` mantida (8.1–8.7), sem remapeamento.
> A **8.1 já está entregue** (projetos Blazor Server, Basic Auth por
> `ADMIN_USUARIO`/`ADMIN_SENHA`, localhost:5019 para SSH tunnel,
> PostgreSQL direto, métricas consultáveis com testes) — não é
> reimplementada; as tasks abaixo são o que resta.
>
> Spec **APROVADO por Carlos em 2027-01-01** (decisões 1–5 fechadas no
> requirements, incluindo gráficos históricos a pedido dele).
> Cada task é implementável e testável separadamente, nesta ordem, em
> branch a partir de `dev-refatoracao`. Merge é do Carlos. Nenhum teste
> automatizado envia mensagem real nem gasta crédito.

## 8.1 — Scaffolding Admin ✅ (já entregue, não refazer)

- [x] Projetos `Admin.Application`, `Admin.Infrastructure`, `Admin.Web`
      (Blazor Server) + `Admin.Tests`, compilando e testando no CI
- [x] Basic Auth com credencial única em variável de ambiente, fechado
      sem configuração; localhost:5019 (SSH tunnel)
- [x] Conexão PostgreSQL direta (Dapper) e métricas agregadas
      (`MetricasAdminDto`) com testes unitários e de integração

## 8.2 — Dashboard usuários

- [x] Home vira dashboard: métricas da 8.1 na tela + episódios por
      estado + entregas/falhas por canal (decisão 5 fechada); menu real
      no lugar do template (remover Counter/Weather)
- [x] Gráficos históricos da Home (RF-808, pedido do Carlos): séries
      diárias agregadas no banco sem tabela nova — check-ins por dia,
      novos usuários por dia, episódios/acionamentos por dia,
      entregas/falhas por canal por dia; período padrão 30 dias com
      seleção 7/30/90, dia vazio = zero, dia America/Sao_Paulo; SVG
      próprio no servidor, sem biblioteca de gráfico, com tabela de
      apoio conferível
- [x] Testes das séries (integração: zero em dia vazio, fuso, período,
      acionamento sem contar tentativa em dobro) e do SVG (unitário:
      escala, série zerada, um ponto)
- [x] Query de usuários paginada com busca nome/e-mail e filtro
      "check-in atrasado" (critério da Fase 7), último check-in, último
      heartbeat e estado do episódio
- [x] Tela de lista (mascarada) + detalhe do usuário (contato de
      emergência integral, decisão 4 fechada), atalhos para 8.3/8.4
      filtrados
- [x] Declarar/corrigir o fuso de "check-in hoje" da 8.1
      (`CURRENT_DATE` do banco vs America/Sao_Paulo)
- [x] Testes de integração da query (paginação, busca, filtro,
      usuário sem check-in, episódio aberto) e unitários de
      máscara/filtro
- **Aceite:** Build & Test verde; lista nunca carrega a tabela inteira

- Leituras da implementação (2027-01-01): episódio por estado conta o
  episódio mais recente de cada usuário (antigo encerrado não infla);
  "sem check-in há 2 dias" alinhado ao critério da Fase 7 (sem ontem nem
  hoje, dia America/Sao_Paulo — a 8.1 usava `CURRENT_DATE` do banco);
  atalhos do detalhe apontam para `notificacoes?usuario=` (8.3) e
  `usuarios/{id}/checkins` (8.4), telas das próximas tasks; Counter/Weather
  removidos do menu e os arquivos apagados em commits próprios (o
  push de snapshot não deleta arquivo).

## 8.3 — Dashboard notificações

- [x] Leitura do histórico no Admin (query própria espelhando a 7.6,
      leitura do design; ou mover para `Shared` se o Carlos preferir),
      filtros usuário/período/estado, paginação 200/500, destino
      mascarado
- [x] Tela de notificações: episódios e tentativas, mais recentes
      primeiro, erro sem segredo, sem corpo de mensagem
- [x] Testes de integração (filtros combinados, ordem, vazio, máscara)
- **Aceite:** o que a 7.5 registrou aparece na tela sem tocar na
      máquina de estados

- Leituras da implementação (2027-01-01): query própria no Admin
  (leitura (a) do design), filtros também por episódio D como na 7.6;
  tela em `notificacoes` (atalho `?usuario=` da 8.2 funciona) com
  filtros de estado/período/D, linha de episódio destacada e link de
  volta ao usuário; período da tela é dia America/Sao_Paulo com fim
  exclusivo. Visual Blazor só o teste manual do Carlos prova.

## 8.4 — Dashboard check-ins

- [x] Query de check-ins por usuário paginada (data local +
      `criado_em`) e último heartbeat
- [x] Tela/aba no detalhe do usuário, sem coordenada/mapa
- [x] Testes de integração da query
- **Aceite:** histórico de um usuário conferível sem SQL na mão

- Leituras da implementação (2027-01-01): tela própria em
  `usuarios/{id}/checkins` (atalho da 8.2), cabeçalho com último
  check-in, dias desde o último, último sinal do aparelho e atraso
  pelo critério da Fase 7; período sobre a data local com extremos
  inclusivos, paginação 50/200 (um check-in por dia); usuário
  inexistente devolve `null` e sem check-in devolve página vazia;
  latitude/longitude não são selecionadas na query nem existem nos
  DTOs (teste de reflexão + integração com coordenada gravada).
  Visual Blazor só o teste manual do Carlos prova.

## 8.5 — Testes de envio

- [x] Endpoint interno na API para disparo de teste (segredo
      compartilhado em variável de ambiente, comparação em tempo
      constante), usando os canais da Fase 7 com texto de teste fixo;
      canal desativado devolve desativado com as variáveis que faltam
- [x] Registro do disparo manual (tabela nova, migration no próximo
      número livre após a V006 — confirmar) fora da tabela de episódios
- [x] Tela de testes: canal, destino digitado, confirmação mostrando
      destino, resultado tipado exibido; testes recentes listados
- [x] Testes com canais fake na API (segredo errado não envia,
      desativado, sucesso/falha) e no Admin; nenhum envio real
  - Leituras da implementação (2027-01-01): segredo em
    `ADMIN_TESTE_ENVIO_SEGREDO` (mesma variável na API e no Admin),
    header `X-ProvaVida-Admin-Segredo`, rota `POST /interno/testes-envio`;
    sem segredo na API a rota responde 404 (fechada), segredo errado 401,
    comparação em tempo constante sobre SHA-256. Admin lê
    `PROVAVIDA_API_URL` + o segredo; sem configuração devolve desativado
    nomeando as variáveis. Registro em `testes_envio_admin` (V007,
    próximo número livre confirmado), só destino mascarado. WhatsApp de
    teste usa template Meta próprio opcional
    (`TWILIO_WHATSAPP_TEMPLATE_TESTE`): sem ele só o teste fica desativado,
    emergência não depende dele. Trava contra disparo repetido: mesmo
    canal+destino em 60s devolve o resultado anterior sem reenviar
    (memória do processo). Textos fixos em `TemplatesTesteEnvio`,
    identificando-se como teste nos 4 canais.
- **Aceite:** testar canal sem esperar episódio nem poluir o histórico
      de emergência

## 8.6 — Controle de backup

- [x] Levantar com o Carlos o que já existe na VM (rotina de `pg_dump`,
      destino, retenção) e declarar no tasks o que foi encontrado
- [x] Tela de backup: último backup (quando, tamanho, caminho) a
      partir do que a rotina produz; se não houver rotina, a tela diz
      isso em vez de fingir
- [x] Disparo manual com comando fixo no código, timeout e registro
      de auditoria (decisão 2 fechada autoriza); sem restore e sem
      download pela tela nesta fase
- [x] Testes da leitura de estado e do montador de comando (sem rodar
      `pg_dump` de verdade em teste)
- Levantamento (2027-01-01, Carlos apontou a branch `backup-original`):
  lá existia `BackupDatabaseJob` (Hangfire, diário 23h55 UTC = 20h55 SP)
  com `pg_dump` plain para
  `/opt/provavida/backups/provavida-AAAAMMDD-HHMMSS.sql`, retenção dos
  últimos 30, senha via `PGPASSWORD`. Na linha atual esse job **não
  existe** — a API atual não tem Hangfire nem backup automático; o spec
  não pede o job de volta, então a 8.6 é tela de estado + disparo manual
  reaproveitando pasta/nome/retenção do backup-original. Leituras:
  pasta/retenção/binário por `BACKUP_PASTA`/`BACKUP_RETENCAO`/
  `BACKUP_PG_DUMP` com os padrões antigos; nome com hora
  America/Sao_Paulo; escreve `.parcial` e renomeia só no sucesso (falha
  não deixa arquivo com nome de válido); auditoria em `backups_admin`
  (V008, tolerando tabela ausente); tela declara janela de graça aberta
  e a ausência de rotina automática. Visual Blazor só o teste manual do
  Carlos prova.
- **Aceite:** estado do backup visível sem SSH; disparo, se existir,
      não aceita entrada da tela como comando

## 8.7 — Testes e fechamento

- [x] Revisão RF-801–RF-808 contra o código, matriz RF × prova no
      tasks.md; lacuna vira teste, divergência vira correção
- [x] Testes do Basic Auth (401 sem credencial/errada/sem variáveis;
      passa com a certa; bypass só infraestrutura Blazor)
- [x] Roteiro manual controlado: subir o Admin local/VM via SSH tunnel
      com a credencial do Carlos, conferir cada tela com dados de
      teste, disparar teste de envio para o próprio Carlos (depende
      das credenciais da Fase 7), conferir backup; caixinha
      passou/falhou por passo
      (`.kiro/specs/fase-8-admin/roteiro-manual-controlado.md`)
- [ ] Executar o roteiro manual (Carlos) — fica desmarcado até ele
      rodar
- **Aceite:** fase fecha com o roteiro executado e resultado registrado;
      o que teste automatizado não prova fica declarado

### Revisão RF-801–RF-808 × prova (2027-01-01)

Uma divergência real encontrada e corrigida nesta task, com teste:
o bypass do Basic Auth era `StartsWith` puro — `/_blazor-malicioso`
passava sem credencial, contra o RF-801.1 ("bypass só infraestrutura
Blazor"). Agora prefixo de diretório exige fronteira (`/_blazor` ou
`/_blazor/...`) e `favicon.ico`/`not-found` são exatos. De quebra, a
comparação usuário/senha virou tempo constante sobre SHA-256, mesmo
padrão do segredo da 8.5 (RF-801.4). Nenhuma outra divergência de
código encontrada; o restante foi lacuna de prova, fechada com os
testes do Basic Auth.

| RF | Prova |
|---|---|
| 801.1 toda rota atrás do Basic Auth | `Program.cs` (middleware antes de `MapRazorComponents`, 7 páginas) + `BasicAuthMiddleware87Tests` (401 sem/errada, bypass só infraestrutura com fronteira) |
| 801.2 sem variáveis, fechado | `BasicAuthMiddleware87Tests.SemVariaveisConfiguradas_*` (null/vazio/espaço) |
| 801.3 só localhost | `Program.cs` `UseUrls("http://localhost:5019")`; prova final é o roteiro manual (fechar o túnel = inacessível) |
| 801.4 credencial só em ambiente | middleware lê `ADMIN_USUARIO`/`ADMIN_SENHA` do ambiente, comparação em tempo constante, log só path/IP; teste confere senha fora da resposta 401 |
| 802 usuários | `AdminDashboard82IntegrationTests.Listar_MascaraBuscaFiltroAtrasadoEPaginacao` + `Detalhe_ContatoIntegralEInexistenteNulo`; máscara/filtro unitários |
| 803 notificações | `AdminNotificacoes83IntegrationTests` (filtros combinados, ordem, máscara, episódio inteiro) + unitários de filtro/máscara; sem corpo de mensagem no DTO |
| 804 check-ins | `AdminCheckins84IntegrationTests` (isolamento, período, heartbeat, atraso) + `Dtos_NaoExpoemLocalizacao` (reflexão) |
| 805 testes de envio | `TesteEnvio85Tests` na API (404 sem segredo, 401 errado sem enviar, desativado nomeando variáveis, trava 60s, textos literais) + `AdminTestesEnvio85Tests`/integração no Admin; registro V007 fora de episódios |
| 806 backup | `AdminBackup86Tests` (estado, comando fixo sem senha nos argumentos, falha sem parcial, retenção, desativado); sem restore/download na tela; auditoria V008 |
| 807 testes/segurança | integração Testcontainers + unitários por task (8.2–8.6), Basic Auth nesta task, nenhum teste envia real; auditoria 8.5 V007 / 8.6 V008 |
| 808 métricas/gráficos | `AdminDashboard82IntegrationTests.Series_*`/`EpisodiosPorEstado_*`, `AdminMetricasQueryService*Tests`, `GraficoBarrasSvgTests` (escala, zerada, um ponto) |

O que a revisão **não** prova, declarado: visual Blazor das telas,
túnel SSH e credencial real na VM, provedor aceitando teste de envio
(depende das credenciais da Fase 7), `pg_dump` real na VM e o Admin
cabendo folgado nos 951 MB — tudo isso é o roteiro manual acima, com
execução do Carlos desmarcada até ele rodar.
