# Design — Fase 8: Painel Admin

> **Status: APROVADO por Carlos em 2027-01-01** com as decisões 1–5 do
> requirements: Blazor em localhost via SSH tunnel (não publicar);
> leitura + testes de envio + backup, sem agir sobre usuário/episódio;
> credencial única em variável de ambiente, sem 2FA; lista mascarada,
> detalhe integral, sem localização; métricas da 8.1 + episódios por
> estado + entregas/falhas por canal + gráficos históricos (pedido
> dele além da recomendação).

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
  **integral** (decisão 4 fechada; na lista, mascarado) + atalhos para
  check-ins (8.4) e notificações (8.3) dele.
- Corrigir/declarar o fuso da métrica "check-in hoje" da 8.1
  (`CURRENT_DATE` do banco vs dia America/Sao_Paulo) ao ligar as
  métricas na Home.


### 8.2 (Home) — Métricas e gráficos históricos (RF-808)

- Home mostra as quatro métricas da 8.1 + episódios por estado atual
  (contagem sobre a linha `tipo='episodio'` mais recente de cada
  episódio aberto) + entregas/falhas por canal nos últimos 7 dias
  (tentativas `status='enviado'`/`'falhou'` agrupadas por `canal`).
- **Séries diárias, agregadas no banco, sem tabela nova.** Cada série é
  uma query de contagem por dia sobre a tabela de origem, com
  `generate_series` do período fazendo LEFT JOIN para dia sem dado
  virar zero (não sumir do eixo); dia = America/Sao_Paulo
  (`(criado_em AT TIME ZONE 'America/Sao_Paulo')::date`; em `checkins`
  a própria `data` já é a data local do aparelho):
  - check-ins por dia: `checkins` agrupado por `data`;
  - novos usuários por dia: `usuarios.criado_em`;
  - episódios abertos por dia e acionamentos por dia:
    `notificacoes_emergencia` com `tipo='episodio'` / `tipo='acionamento'`
    por `criado_em` (acionamento conta episódio acionado, não tentativa:
    uma linha por canal existe — contar `DISTINCT usuario_id,
    data_ultimo_checkin` ou a transição de estado; a query declara qual
    e o teste fixa o significado);
  - entregas/falhas por canal por dia: tentativas
    (`tipo IN ('aviso_usuario','acionamento','retorno')`) por `canal` e
    `status IN ('enviado','falhou')` — `desativado` fora do gráfico de
    entrega/falha (não é falha do provedor; aparece na tela 8.5/8.3).
- **Sem snapshot diário:** as tabelas de origem já são o histórico —
  check-ins e notificações não são apagados pelo produto, então a
  série é derivável a qualquer tempo. Limites declarados: usuário
  excluído some retroativamente da série de novos usuários (cascade) e
  episódio só guarda o estado atual (a série de episódios abertos usa
  `criado_em` da linha de estado, que não muda de dia). Se um dia a
  série precisar sobreviver a exclusão ou ficar pesada, aí sim tabela
  de snapshot — não nesta fase, com poucos usuários a agregação é
  trivial para o Postgres da VM.
- **Período:** padrão 30 dias, seleção 7/30/90 na tela; a query recebe
  início/fim como parâmetros tipados e devolve no máximo 90 pontos por
  série — nada de linha a linha na memória.
- **Desenho do gráfico: SVG próprio renderizado no servidor** (componente
  Blazor que recebe os pontos e emite barras/linha com eixo e rótulos),
  sem biblioteca de gráfico e sem JavaScript novo. Motivo: biblioteca
  Blazor de gráfico (ex.: ApexCharts/Chart.js via interop) arrasta JS
  pesado e dependência nova para desenhar no máximo 90 pontos de barra
  num painel pessoal em localhost; SVG próprio é zero dependência, zero
  licença nova, peso desprezível na VM de 951 MB e testável como função
  pura (pontos → coordenadas). Valores conferíveis: rótulo no eixo,
  máximo destacado e tabela de apoio recolhível com os números por dia
  — o Carlos confere contra o banco se desconfiar do desenho.
- Testes: integração das queries de série (dia vazio vira zero, fuso
  America/Sao_Paulo na virada do dia, período respeitado, acionamento
  não conta tentativa em dobro) e unitários do componente SVG
  (escala, série toda zero, um ponto só).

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
  coordenada (decisão 4 fechada).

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
- Disparo manual autorizado (decisão 2 fechada): comando **fixo**
  no código (`pg_dump` com parâmetros constantes, destino e nome
  gerados pelo servidor), executado como processo filho com timeout,
  sem nenhuma entrada da tela virando argumento de shell. Resultado e
  duração registrados (auditoria). Sem restore e sem download pela
  tela nesta fase (decisão 2 fechada).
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
- Lista sempre com destino mascarado; detalhe do usuário integral,
  sem localização (decisão 4 fechada); corpo de mensagem não existe;
  segredo nunca em tela/log.
- Toda ação que envia ou escreve (8.5/8.6) registrada com quando, o
  quê e resultado. Um admin só — auditoria é para ele mesmo lembrar o
  que disparou, não controle de acesso.
- SQL sempre parametrizado (Dapper), busca do usuário nunca concatenada.

## O que este design não prova

- Que o Blazor Server cabe folgado na VM junto com tudo (medir no
  deploy); que Twilio/Gmail aceitam os testes (depende das credenciais
  da Fase 7, ainda pendentes); que as séries históricas continuam
  baratas quando houver muitos usuários (agregação por dia com índice
  em `criado_em` — conferir plano se um dia pesar). Isso é o roteiro
  manual da última task.
