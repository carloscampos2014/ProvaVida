# Design — Fase 8: Painel Admin

> **Status: RASCUNHO para revisão do Carlos** (2027-01-01). Assume as
> recomendações das DECISÕES PENDENTES 1–5 do requirements (manter
> Blazor em localhost via SSH tunnel; leitura + testes de envio +
> backup; credencial única sem 2FA; lista mascarada/detalhe integral;
> métricas da 8.1 + estado dos episódios e entregas por canal). Se ele
> escolher outra opção, este design muda nos pontos marcados.

## Onde vive (já decidido pela 8.1, mantido)

- `src/Admin/ProvaVida.Admin.Web` — Blazor Server, `localhost:5019`,
  Basic Auth por `ADMIN_USUARIO`/`ADMIN_SENHA`, PostgreSQL direto via
  Dapper (`DB_CONNECTION_STRING`). Sem endpoint público, sem tela no
  MAUI, sem passar pela API para leitura.
- Serviço systemd próprio na VM quando for para produção (nome a
  definir no deploy, fora deste spec) — a VM de 951 MB já roda API,
  LicenseManager, Minecraft, Postgres, Netdata e fail2ban; Blazor
  Server parado consome pouco, mas é mais um processo: declarar no
  roteiro de deploy e medir, não assumir.
- Páginas do template (Counter/Weather) são removidas na primeira task
  que mexer no menu; Home vira o dashboard de métricas.

## Estrutura por task

### 8.2 — Usuários

- Query nova na `Admin.Infrastructure` (padrão
  `AdminMetricasQueryService`): lista paginada com busca por nome/e-mail
  e filtro "atrasado", juntando último check-in (`checkins`), último
  heartbeat (`heartbeats`) e estado do episódio aberto
  (`notificacoes_emergencia`, linha `tipo='episodio'` mais recente).
  SQL explícito, cláusulas condicionais só com filtro preenchido,
  `LIMIT`/`OFFSET` com teto — nada de tabela inteira em memória.
- Detalhe do usuário: dados cadastrais + contato de emergência
  (integral ou mascarado conforme DECISÃO PENDENTE 4) + atalhos para
  check-ins (8.4) e notificações (8.3) dele.
- Corrigir/declarar o fuso da métrica "check-in hoje" da 8.1
  (`CURRENT_DATE` do banco vs dia America/Sao_Paulo) ao ligar as
  métricas na Home.

### 8.3 — Notificações

- Reaproveita a leitura da 7.6. Atenção à fronteira de projetos: o
  `IHistoricoNotificacoesEmergenciaRepository` vive na
  `Api.Application` e a implementação na `Api.Infrastructure`; o Admin
  **não** referencia os projetos da API hoje. Opções de desenho:
  (a) Admin consulta `notificacoes_emergencia` com query própria,
  espelhando filtros/máscara da 7.6 (duplica SQL, zero acoplamento);
  (b) Admin referencia `Api.Application`+`Api.Infrastructure` e usa o
  repositório pronto (acopla Admin ao deploy da API e arrasta o worker
  e os canais para dentro do processo do painel — indesejado);
  (c) mover a leitura para `Shared` (mexe em código da Fase 7 já
  mergeado).
  **Leitura assumida: (a)**, com a máscara de destino reaproveitada como
  regra testada dos dois lados. Se o Carlos preferir (c), é refactor
  pequeno e declarado, feito na 8.3.
- Filtros da tela = filtros da 7.6 (usuário, período, episódio D,
  estado), paginação 200/500, destino mascarado sempre na lista.

### 8.4 — Check-ins

- Query por usuário: `checkins` (data local, `criado_em`) paginado,
  mais recentes primeiro; último heartbeat em destaque. Sem mapa, sem
  coordenada (DECISÃO PENDENTE 4).

### 8.5 — Testes de envio

- Os canais vivem na API (`IEmailEmergenciaService`,
  `IWhatsAppEmergenciaService`, `ISmsEmergenciaService`,
  `ILigacaoEmergenciaService`, implementações Twilio/Gmail na
  `Api.Infrastructure`, desativados sem `EMAIL_*`/`TWILIO_*`). O Admin
  não tem essas implementações nem as credenciais hoje. Opções:
  (a) Admin referencia os projetos da API e instancia os canais com as
  mesmas variáveis de ambiente (credencial duplicada em dois serviços
  da VM, acoplamento do item 8.3b);
  (b) Admin pede para a API enviar, via endpoint interno novo na API
  protegido por segredo compartilhado em variável de ambiente (a API
  continua dona dos canais e das credenciais; Admin só dispara e
  mostra o resultado);
  (c) mover os canais para `Shared`.
  **Leitura assumida: (b)** — endpoint interno na API, fora do alcance
  público (mesmo segredo padrão das outras variáveis, comparação em
  tempo constante), recebendo canal + destino + texto de teste fixo
  montado no servidor. É a única mudança na API nesta fase e fica
  declarada como tal; sem ela, 8.5 vira duplicar Twilio/Gmail no Admin.
- Texto de teste fixo no código, identificando-se como teste, com os
  parâmetros mínimos (nome de quem testa). Nunca o texto de emergência.
- Registro do disparo manual: tabela nova pequena via migration da API
  (próximo número livre depois da V006 — confirmar na implementação)
  ou log estruturado? **Leitura assumida: tabela**, porque a tela 8.3
  pode mostrar "testes recentes" ao lado do histórico real sem misturar
  com episódios, e log some na rotação. Auditoria RF-807.4 mora aqui e
  na 8.6.
- Confirmação na tela mostrando destino e canal antes de enviar;
  resultado tipado do canal (enviado/falhou/desativado + id do provedor)
  exibido como veio, sem inventar sucesso.

### 8.6 — Backup

- Primeiro descobrir o que já existe na VM (rotina/cron de `pg_dump`,
  destino, retenção) — o spec não inventa: a task começa por esse
  levantamento com o Carlos. Tela mostra último backup (quando,
  tamanho, caminho) lendo o que a rotina já produz.
- Disparo manual, se autorizado (DECISÃO PENDENTE 2): comando **fixo**
  no código (`pg_dump` com parâmetros constantes, destino e nome
  gerados pelo servidor), executado como processo filho com timeout,
  sem nenhuma entrada da tela virando argumento de shell. Resultado e
  duração registrados (auditoria). Sem restore pela tela, sem download
  nesta fase (recomendação; DECISÃO PENDENTE 2 pode mudar o download).
- Cuidado de VM pequena: `pg_dump` de banco pequeno é leve, mas rodar
  em horário de episódio (20h50 detecção) é evitável — o disparo é
  manual, quem escolhe a hora é o Carlos; declarar na tela se houver
  janela de graça aberta.

### 8.7 — Testes

- `tests/Admin/ProvaVida.Admin.Tests` já existe com unitários e
  integração (Testcontainers) das métricas: seguir o padrão. Queries
  novas ganham integração; máscara/filtro/paginação ganham unitário;
  Basic Auth ganha teste de middleware (401 sem credencial, errada,
  sem variáveis; passa com a certa; bypass só nos paths de
  infraestrutura).
- Endpoint interno de teste de envio (8.5b) testa com canais fake na
  API: segredo errado não envia, canal desativado devolve desativado,
  nenhum teste gasta crédito.
- Blazor em si (componente) não é testado por renderização nesta fase —
  a lógica mora nas queries/serviços testáveis; a tela é conferida no
  roteiro manual. Limite declarado, mesmo espírito do MAUI fora do CI.

## Segurança e privacidade (resumo)

- Localhost + SSH tunnel + Basic Auth de credencial única em variável
  de ambiente; fechado sem credencial configurada.
- Lista sempre com destino mascarado; detalhe conforme DECISÃO
  PENDENTE 4; corpo de mensagem não existe; segredo nunca em tela/log.
- Toda ação que envia ou escreve (8.5/8.6) registrada com quando, o
  quê e resultado. Um admin só — auditoria é para ele mesmo lembrar o
  que disparou, não controle de acesso.
- SQL sempre parametrizado (Dapper), busca do usuário nunca concatenada.

## O que este design não prova

- Que o Blazor Server cabe folgado na VM junto com tudo (medir no
  deploy); que o túnel SSH é o fluxo que o Carlos quer no dia a dia
  (DECISÃO PENDENTE 1); que Twilio/Gmail aceitam os testes (depende das
  credenciais da Fase 7, ainda pendentes). Isso é o roteiro manual da
  última task.
