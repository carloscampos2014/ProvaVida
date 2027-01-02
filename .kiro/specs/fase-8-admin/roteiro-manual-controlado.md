# Roteiro manual controlado — Fase 8 (Painel Admin)

> Task 8.7. Executado pelo Carlos, **via SSH tunnel, com ele mesmo
> como destino dos testes de envio**, antes de considerar a fase
> fechada. Teste automatizado não prova o visual Blazor, o túnel, a
> credencial real nem provedor aceitando — este roteiro é essa prova.
> A fase só fecha com o resultado registrado no fim deste arquivo
> (tasks.md, aceite da 8.7).
>
> ⚠️ **Nunca cole segredo no chat nem neste arquivo.** Credenciais vão
> direto nas variáveis de ambiente da VM, por você. Aqui só entram
> nomes de variáveis e resultados (passou/falhou).

## Pré-requisitos (antes de começar)

- [ ] VM de pé e Admin da branch `feature/fase-8-admin` rodando nela
      (serviço systemd do Admin é decisão de deploy sua; o painel
      ouve só em `localhost:5019` — se abrir de fora da VM, **pare**:
      isso reprova o RF-801.3)
- [ ] Variáveis de ambiente do Admin configuradas na VM (valores você
      preenche lá; nenhum valor neste documento):

```bash
ADMIN_USUARIO=<usuario do painel>
ADMIN_SENHA=<senha do painel>
DB_CONNECTION_STRING=<conexao do banco do ProvaVida>
# Testes de envio (8.5) — segredo igual ao da API:
PROVAVIDA_API_URL=http://localhost:<porta da API na VM>
ADMIN_TESTE_ENVIO_SEGREDO=<mesmo valor configurado na API>
# Backup (8.6) — opcionais, padrões do backup-original:
BACKUP_PASTA=/opt/provavida/backups
BACKUP_RETENCAO=30
BACKUP_PG_DUMP=pg_dump
```

- [ ] Para o passo de testes de envio **real**: credenciais da Fase 7
      na API (`EMAIL_*`/`TWILIO_*`, ver roteiro da Fase 7). Sem elas, o
      passo confere só o estado "desativado" nomeando as variáveis —
      isso também é resultado válido, registre qual foi
- [ ] Uma conta de teste sua no app (a mesma do roteiro da Fase 7
      serve), para conferir lista/detalhe/check-ins com dado conhecido

## Abrir o túnel e entrar

No seu PC, com o túnel aberto enquanto testa (troque só o host/usuário
SSH da sua VM — é o único dado que este roteiro não conhece):

```bash
ssh -L 5019:localhost:5019 <usuario>@<host-da-vm>
```

Depois abra `http://localhost:5019` no navegador.

- [ ] ☐ passou ☐ falhou — sem digitar credencial, o navegador pede
      usuário/senha (401) e nenhuma tela aparece
- [ ] ☐ passou ☐ falhou — senha errada continua pedindo, sem entrar
      e sem mostrar a senha certa em lugar nenhum
- [ ] ☐ passou ☐ falhou — credencial certa entra na Home

## Home — métricas e gráficos (RF-808)

- [ ] ☐ passou ☐ falhou — as 4 métricas (total, novos em 7 dias,
      check-in hoje, sem check-in há 2 dias) batem com o que você
      sabe do banco; na dúvida, confira uma com SQL:

```sql
SELECT count(*) FROM usuarios;
SELECT count(DISTINCT usuario_id) FROM checkins
WHERE data = (now() AT TIME ZONE 'America/Sao_Paulo')::date;
```

- [ ] ☐ passou ☐ falhou — episódios por estado e entregas/falhas por
      canal (7 dias) aparecem; sem episódio nenhum, zero declarado,
      não tela quebrada
- [ ] ☐ passou ☐ falhou — gráficos históricos trocam entre 7/30/90
      dias, dia sem dado aparece como zero e a tabela de apoio de um
      gráfico confere com o banco (ex.: check-ins de um dia)

```sql
SELECT data, count(*) FROM checkins GROUP BY data ORDER BY data DESC LIMIT 7;
```

## Usuários — lista mascarada, detalhe integral (RF-802)

- [ ] ☐ passou ☐ falhou — lista mostra nome, e-mail **mascarado**,
      cadastro, último check-in, último heartbeat e estado do
      episódio; busca pelo nome/e-mail da conta de teste encontra
- [ ] ☐ passou ☐ falhou — filtro "check-in atrasado" destaca quem
      está sem check-in ontem e hoje (conta de teste preparada no
      roteiro da Fase 7 serve para conferir)
- [ ] ☐ passou ☐ falhou — detalhe da conta de teste mostra o contato
      de emergência **integral** e os atalhos para notificações e
      check-ins dela funcionam

## Notificações (RF-803)

- [ ] ☐ passou ☐ falhou — histórico lista episódios e tentativas,
      mais recentes primeiro, destino **mascarado**, sem corpo de
      mensagem; filtros usuário/período/estado combinam
- [ ] ☐ passou ☐ falhou — o que o roteiro da Fase 7 registrou (se já
      executado) aparece aqui igual; erro, se houver, sem segredo

## Check-ins do usuário (RF-804)

- [ ] ☐ passou ☐ falhou — histórico da conta de teste com data do
      aparelho e chegada ao servidor, mais recentes primeiro, filtro
      de período funcionando
- [ ] ☐ passou ☐ falhou — último sinal do aparelho visível e
      **nenhuma localização** em lugar nenhum da tela

## Testes de envio — consigo mesmo (RF-805)

Um canal por vez, sempre para o **seu** e-mail/número:

- [ ] ☐ passou ☐ falhou — tela pede confirmação mostrando canal e
      destino antes de enviar; cancelar não envia nada
- [ ] ☐ passou ☐ falhou — e-mail de teste chega (ou, sem credencial
      da Fase 7, resultado "desativado" nomeando as variáveis que
      faltam — registre qual dos dois)
- [ ] ☐ passou ☐ falhou — WhatsApp/SMS de teste chegam se configurados,
      com texto que se identifica como teste, nunca o de emergência
- [ ] ☐ passou ☐ falhou — ligação de teste toca e lê o texto de
      teste, se configurada (custa centavos; é a sua linha)
- [ ] ☐ passou ☐ falhou — disparar o mesmo canal+destino de novo em
      seguida não envia duas vezes (trava de 60s) e os testes recentes
      listam destino mascarado e resultado

## Backup manual (RF-806)

- [ ] ☐ passou ☐ falhou — tela mostra o estado real da pasta
      (último backup, tamanho, quantidade) ou declara que não há
      nenhum, sem fingir
- [ ] ☐ passou ☐ falhou — disparo manual com confirmação gera arquivo
      novo `provavida-AAAAMMDD-HHMMSS.sql` em `/opt/provavida/backups`
      (confira com `ls -lh /opt/provavida/backups` na VM) e o disparo
      aparece nos recentes; **sem** botão de restore nem download
- [ ] ☐ passou ☐ falhou — retenção respeitada: nunca mais de 30
      arquivos (ou o `BACKUP_RETENCAO` configurado)

> ⚠️ Backup manual roda `pg_dump` na VM de 951 MB: evite disparar às
> 20h50 (detecção da Fase 7). A tela avisa se houver janela de graça
> aberta — se avisar, espere ela fechar.

## Fechamento

- [ ] ☐ passou ☐ falhou — fechar o túnel (Ctrl+C no SSH) torna o
      painel inacessível de novo; nada do Admin responde de fora

**Aprovado** = todos os passos "passou" (passo de envio sem credencial
vale pelo estado desativado declarado, registrado como tal).
**Reprovado** = qualquer tela fora do Basic Auth, destino integral em
lista, localização visível, segredo em tela/log, teste de envio com
texto de emergência, restore/download na tela de backup, ou painel
respondendo fora do túnel. Reprovado vira correção na branch antes do
merge, não nota de rodapé.

## Resultado (preencher ao executar)

- Data: ____  •  Branch/commit testado: ____
- Envio real testado? ☐ sim, canais: ____  ☐ só desativado
- Passou/falhou por seção: Home ____ • Usuários ____ •
  Notificações ____ • Check-ins ____ • Envio ____ • Backup ____
- Observações/custo dos testes: ____
