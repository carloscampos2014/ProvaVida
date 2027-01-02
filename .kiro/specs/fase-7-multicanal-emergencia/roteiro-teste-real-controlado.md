# Roteiro de teste real controlado — Fase 7 (multicanal emergência)

> Task 7.7. Este roteiro é executado pelo Carlos, **com ele mesmo como
> usuário e como contato de emergência**, antes de qualquer terceiro
> receber mensagem. Nenhum teste automatizado prova provedor aceitando
> de verdade, template aprovado, ligação atendida ou e-mail fora do
> spam — este teste é essa prova. A fase só fecha com o resultado
> registrado no fim deste arquivo (tasks.md, aceite da 7.7).
>
> ⚠️ **Nunca cole segredo no chat nem neste arquivo.** Credenciais vão
> direto no `/etc/provavida/env` da VM, por você. Aqui só entram nomes
> de variáveis e resultados.

## Pré-requisitos (antes de começar)

- [ ] Conta Twilio criada, com saldo (o teste gasta centavos; ver
      "Custos esperados")
- [ ] Número Twilio registrado no WhatsApp Business e **3 templates
      aprovados pela Meta**, com os textos literais do RF-706:
      acionamento ao contato (variáveis {{1}}/{{2}} = nome),
      aviso ao usuário (sem variáveis) e retorno ({{1}} = nome,
      {{2}} = data). Conferir contra
      `TemplatesWhatsAppEmergencia` no código — texto da Meta e texto
      do código têm que ser o mesmo
- [ ] Número Twilio para SMS e para voz (podem ser o mesmo número,
      se ele tiver as duas capacidades)
- [ ] Gmail com App Password para o SMTP
- [ ] VM de pé e API da branch `feature/fase-7-multicanal` rodando
      nela (merge/deploy é decisão sua; este roteiro assume a API com
      a Fase 7 no ar — sem isso, nada abaixo acontece)
- [ ] Variáveis no `/etc/provavida/env` (valores você preenche lá;
      nenhum valor neste documento):

```bash
EMAIL_HOST=smtp.gmail.com
EMAIL_PORT=587
EMAIL_USUARIO=<seu gmail>
EMAIL_SENHA=<app password do gmail>
TWILIO_ACCOUNT_SID=<sid da conta>
TWILIO_AUTH_TOKEN=<auth token>
TWILIO_WHATSAPP_FROM=whatsapp:+55<numero registrado>
TWILIO_WHATSAPP_TEMPLATE_CONTATO=<id do template aprovado>
TWILIO_WHATSAPP_TEMPLATE_AVISO_USUARIO=<id do template aprovado>
TWILIO_WHATSAPP_TEMPLATE_RETORNO=<id do template aprovado>
TWILIO_SMS_FROM=+55<numero sms>
TWILIO_VOICE_FROM=+55<numero voz>
```

- [ ] Reiniciar o serviço da API e conferir no log que **nenhum canal**
      anunciou "desativado" por falta de variável (o log lista só os
      nomes faltantes, nunca valores). Se algum canal anunciar
      desativado, corrigir a variável antes de seguir

## Conta de teste e o atalho sem esperar 48h

Não existe botão de "forçar episódio" no produto (de propósito). O
caminho seguro para não esperar 2 dias é preparar o passado direto no
banco, **só na sua conta de teste**:

1. Crie uma conta de teste no app com **você como contato de
   emergência** (seu e-mail e seu WhatsApp reais — é você quem recebe
   tudo).
2. Faça um check-in hoje pelo app e sincronize.
3. Na VM, com `psql` no banco do ProvaVida, recue esse check-in para
   anteontem e apague os heartbeats da conta de teste (troque só o
   e-mail da conta de teste; confira o `SELECT` antes do `UPDATE`):

```sql
SELECT id, nome, email FROM usuarios WHERE email = '<email da conta de teste>';

UPDATE checkins SET data = CURRENT_DATE - 2
WHERE usuario_id = (SELECT id FROM usuarios WHERE email = '<email da conta de teste>');

DELETE FROM heartbeats
WHERE usuario_id = (SELECT id FROM usuarios WHERE email = '<email da conta de teste>');
```

> ⚠️ Isso mexe no banco de produção da VM. Faça só com o e-mail da
> conta de teste conferido no `SELECT`, e nunca sem o `WHERE`.
> Alternativa sem tocar no banco: criar a conta, fazer check-in e
> simplesmente não abrir o app por 2 dias — a detecção do segundo dia
> às 20h50 pega o episódio. Demora, mas é o caminho "de verdade".

4. **Não abra o app** depois disso até o passo que pedir: abrir gera
   heartbeat e suspende o episódio (camada 1) — o que, aliás, é o
   passo 1 abaixo, se quiser provar a suspensão antes.

## Passos

Anote a hora de cada evento. Detecção é **20h50 (Brasília)**; janela de
graça de **6h**; acionamento esperado **~02h50**.

### 1. Suspensão por heartbeat (camada 1) — opcional, um dia antes

1. Com o check-in recuado (conta elegível), abra o app uma vez durante
   o dia (gera heartbeat) e feche.
2. Às 20h50, **esperado:** nenhum aviso chega. No banco, episódio
   `heartbeat_ativo`:

```sql
SELECT tipo, canal, status, criado_em FROM notificacoes_emergencia
WHERE usuario_id = (SELECT id FROM usuarios WHERE email = '<email da conta de teste>')
ORDER BY criado_em;
```

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 2. Aviso da camada 2 + janela de graça

1. No dia seguinte, não abra o app. Apague os heartbeats de novo
   (comando do atalho) antes das 20h50.
2. Às 20h50, **esperado:** chegam **e-mail e WhatsApp para você**
   (usuário) com o texto "não recebemos seu check-in há mais de 48
   horas… se não fizer em 6 horas, avisaremos seu contato".
3. No banco: episódio `aguardando_resposta` com `janela_expira_em`
   ≈ 02h50, e duas tentativas `aviso_usuario` com status `enviado`.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 3. Cancelamento com check-in na janela (rodada separada)

1. Repita o passo 2 num outro episódio e, **dentro das 6h**, abra o
   app e faça check-in.
2. **Esperado:** nenhum acionamento ao contato; episódio vira
   `cancelado` quando a janela expira.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 4. Acionamento nos três canais

1. Repita o passo 2 e **não** faça check-in. Não abra o app.
2. ~02h50, **esperado:** chegam para você (contato) **e-mail,
   WhatsApp e SMS** com o texto aprovado literal ("ProvaVida: {nome}
   não faz check-in há mais de 48 horas…"). Confira o texto palavra
   por palavra contra o RF-706 e se o e-mail não caiu no spam.
3. **Esperado:** nenhuma ligação (ao menos um canal entregou).
4. No banco: episódio `disparado`; três tentativas `acionamento`
   `enviado`, com `provedor_id` preenchido nos canais Twilio.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 5. Aviso de retorno

1. Depois do passo 4, abra o app e faça check-in.
2. **Esperado:** chega o aviso de retorno ("voltou a fazer check-in
   hoje…") **só pelos canais que entregaram** no passo 4, uma vez só.
   Fazer outro check-in não repete.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 6. Fallback de ligação (forçar os três a falharem)

1. Novo episódio (repita o atalho). Antes da janela expirar, quebre
   os três canais de propósito **sem apagar credencial**: por exemplo,
   troque temporariamente no perfil da conta de teste o e-mail e o
   WhatsApp **do contato** por valores inválidos… — atenção: a
   ligação usa o mesmo número do contato, então número inválido
   derruba a ligação junto. Para ouvir a ligação, o jeito é manter o
   número certo e derrubar os canais na configuração: comente
   `EMAIL_SENHA` e os três `TWILIO_WHATSAPP_TEMPLATE_*` no
   `/etc/provavida/env`, reinicie a API (e-mail e WhatsApp ficam
   desativados) e deixe o SMS falhar trocando `TWILIO_SMS_FROM` por
   um número que a conta não possui. Mantenha `TWILIO_VOICE_FROM`
   válido.
2. ~02h50, **esperado:** os três canais falham/desativados no
   histórico e **o telefone toca**: voz em português lendo a mensagem
   duas vezes, sem pedir tecla nenhuma.
3. Não atenda a primeira: **esperado** segunda tentativa ~30 min
   depois, e nenhuma terceira. (Ou atenda e confira a leitura ×2 —
   atendida não agenda a segunda.)
4. **Restaure o `/etc/provavida/env`** e reinicie a API ao terminar.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 7. Histórico confere com a realidade

Rode a consulta do passo 1 sem filtro de tipo e confira: cada
tentativa real (aviso, acionamento, ligação, retorno) tem linha com
canal, destino, status, `provedor_id` e erro quando houve — e nenhuma
linha guarda o corpo da mensagem.

Resultado: ☐ passou ☐ falhou — observação: ______________________

## Custos esperados

- E-mail: zero (Gmail SMTP).
- WhatsApp: por conversa/mensagem de template — centavos.
- SMS: 3 segmentos no acionamento, 2 no retorno (acentos, UCS-2) —
  dezenas de centavos por mensagem.
- Ligação: por minuto + detecção de secretária — centavos a poucos
  reais no pior caso das 2 tentativas.
- **Total do roteiro inteiro: poucos reais.** Confira o valor real
  debitado no painel do Twilio e anote abaixo — é o custo por
  acionamento que a fase pede registrado.

## Como desligar tudo depois

1. Remova (ou comente) as variáveis `EMAIL_*` e `TWILIO_*` do
   `/etc/provavida/env` e reinicie a API: os quatro canais voltam a
   desativados, a API sobe normal e nada mais é enviado — o worker
   continua registrando episódios como `desativado` no histórico.
2. Apague a conta de teste pelo app (cascade apaga checkins e
   notificações dela) ou deixe-a sem check-in sabendo que, sem
   credencial, nada sai.

## Critérios de aprovado / reprovado

**Aprovado** se: aviso da camada 2 chegou nos dois canais; acionamento
chegou nos três com texto literal; nenhuma ligação com canal entregue;
ligação tocou só com os três falhando, leu ×2, no máximo 2 tentativas;
retorno chegou uma vez pelos canais certos; histórico bate com o que
aconteceu; custo anotado.

**Reprovado** se qualquer mensagem não chegar sem erro registrado,
chegar com texto diferente do aprovado, duplicar, ligar sem precisar,
ou o histórico não explicar o que houve. Nesse caso, não considerar a
fase pronta para terceiros: registrar a falha aqui e corrigir antes.

## Registro da execução (Carlos)

- Data da execução: ____________
- Custo real debitado no Twilio: ____________
- Resultado geral: ☐ aprovado ☐ reprovado
- Observações: ________________________________________________
