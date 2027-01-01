# Requirements Document

> **Status: RASCUNHO para revisão do Carlos** (2027-01-01). Nenhuma
> decisão abaixo está fechada: as marcadas **DECISÃO PENDENTE** são dele,
> com opções e recomendação; o design assume as recomendações até ele
> dizer outra coisa.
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
| 8.2 | Dashboard usuários — lista de cadastrados e com check-in atrasado | RF-801, RF-802 |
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
   (DECISÃO PENDENTE 1 e 3)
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
4. Dado pessoal além do necessário SHALL seguir a DECISÃO PENDENTE 4
   (contato de emergência e destinos: mascarado ou integral)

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
   integral não sai do banco para a tela (DECISÃO PENDENTE 4 pode mudar
   isso só para a tela de detalhe do usuário, nunca para a lista)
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
3. Nenhuma localização SHALL ser exibida além do que o produto já
   guarda — se check-in guarda coordenada, exibir é DECISÃO PENDENTE 4;
   recomendação: não exibir nesta fase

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
2. Disparar backup manual pela tela SHALL ser possível somente se a
   DECISÃO PENDENTE 2 autorizar ação de escrita; o desenho seguro
   (comando fixo, sem entrada do usuário virando comando) está no
   design
3. Restaurar backup pela tela SHALL **não** existir nesta fase —
   restore é operação destrutiva feita à mão com roteiro, como o
   roteiro de backup/merge já preparado
4. Backup SHALL nunca ser baixável pela tela sem a mesma proteção do
   resto do Admin (localhost + Basic Auth) — e mesmo assim é
   DECISÃO PENDENTE 2

### RF-807 — Testes e segurança do painel (8.7)

#### Acceptance Criteria

1. Queries novas SHALL ter testes de integração no padrão existente
   (`ProvaVida.Admin.Tests`, Testcontainers) e lógicas puras testes
   unitários; nenhum teste envia mensagem real nem gasta crédito
2. Basic Auth SHALL ter teste: sem credencial 401, credencial errada
   401, sem variáveis configuradas 401, credencial certa passa
3. Nenhuma tela SHALL vazar segredo, corpo de mensagem ou destino
   integral fora do que a DECISÃO PENDENTE 4 autorizar
4. Ação do admin que escreve ou envia (8.5, 8.6) SHALL ficar registrada
   com quando e o quê — auditoria simples, um admin só

## DECISÕES PENDENTES (Carlos)

### DECISÃO PENDENTE 1 — Onde o Admin vive

A 8.1 já decidiu Blazor Server em localhost:5019 via SSH tunnel. Opções:
(a) manter assim — só você, pelo túnel; (b) publicar atrás do Cloudflare
com domínio próprio e Basic Auth; (c) largar o Blazor e operar só por
SQL/ferramenta. **Recomendação: (a) manter.** É ferramenta pessoal, o
túnel já é o cadeado, e publicar adiciona superfície de ataque e mais um
serviço exposto na VM de 951 MB sem ganho enquanto não há usuários reais.

### DECISÃO PENDENTE 2 — Admin só lê ou também age

O cronograma já pede duas ações: teste de envio (8.5) e backup (8.6).
Opções: (a) só leitura + essas duas ações do cronograma; (b) também agir
sobre usuário/episódio (desativar usuário, forçar verificação de
inatividade, cancelar episódio); (c) leitura pura, cortando 8.5/8.6 do
cronograma. **Recomendação: (a).** Forçar verificação e cancelar episódio
mexem na máquina de estados da Fase 7 e merecem spec próprio se um dia
fizerem falta; desativar usuário sem o usuário saber é decisão de
produto, não de painel.

### DECISÃO PENDENTE 3 — Como nasce o admin e se há 2FA

Hoje: credencial única em variável de ambiente, sem cadastro, sem papel
no banco, sem 2FA. Opções: (a) manter credencial única + SSH tunnel
(dois cadeados: chave SSH e senha); (b) adicionar 2FA TOTP sobre o
Basic Auth; (c) virar login de verdade com usuário admin no banco.
**Recomendação: (a) manter.** Com localhost+túnel, quem chega na tela já
passou pela chave SSH da VM; 2FA aqui protege contra um atacante que já
está dentro da VM. Reavaliar se um dia publicar (decisão 1b).

### DECISÃO PENDENTE 4 — O que o admin enxerga de dado pessoal

Opções: (a) listas sempre mascaradas (como a 7.6) e detalhe do usuário
mostrando contato de emergência integral — é você operando o seu
sistema, e numa emergência real você pode precisar ligar para o contato;
(b) tudo mascarado sempre, sem exceção; (c) tudo integral em qualquer
tela. **Recomendação: (a).** Lista mascarada evita exposição à toa em
print/log; detalhe integral é a ferramenta de emergência. Localização de
check-in, se existir no banco: não exibir nesta fase em nenhuma opção.

### DECISÃO PENDENTE 5 — Métricas que importam no dashboard

A 8.1 já calcula: total de usuários, novos em 7 dias, check-in hoje,
sem check-in há 2 dias. Opções de acréscimo: (a) só essas quatro na
Home; (b) somar estado dos episódios (quantos aguardando janela,
acionados, suspensos por heartbeat) e entregas/falhas por canal nos
últimos 7 dias; (c) gráficos de série histórica. **Recomendação: (b)**
— é o que responde "o sistema está cuidando de quem sumiu?" sem abrir
tela nenhuma; gráfico histórico é enfeite enquanto há poucos usuários.

## Leituras declaradas (não são decisões do Carlos)

- "Check-in atrasado" usa o critério da Fase 7 (sem check-in ontem nem
  hoje na data local), não um número novo inventado para o painel.
- Fuso das telas: America/Sao_Paulo, com o instante UTC guardado como
  está — a métrica "check-in hoje" da 8.1 usa `CURRENT_DATE` do banco;
  se isso divergir do dia de Brasília, corrigir é parte da 8.2 e fica
  declarado lá.
- Paginação com teto em toda lista; nada de carregar tabela inteira na
  memória da VM de 951 MB.
