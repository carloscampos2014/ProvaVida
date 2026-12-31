# Roteiro manual — Fase 6 (lembretes locais) no Redmi Note 12

> Task 6.4. Este roteiro é executado pelo Carlos no aparelho real
> (Redmi Note 12, HyperOS/Android 15). O CI não compila o projeto MAUI nem
> roda Android, então **este teste é a prova** do comportamento no aparelho.
> A fase só fecha com o resultado registrado aqui embaixo.

## Antes de começar

1. No PC, na pasta do projeto:
   ```powershell
   git checkout feature/fase-6-push
   git pull
   ```
2. Rebuild e deploy do app Android no Redmi do jeito que você já faz.
   **Esperado:** compila sem erro. Se der erro de compilação, para aqui e
   me cola o erro — o resto do roteiro depende disso.
3. Anota a hora em que cada notificação **deveria** aparecer e a hora em que
   ela **apareceu de verdade**. A diferença é o atraso do HyperOS, que a
   gente quer medir (passo 9).

## O atalho do relógio adiantado (usado em vários passos)

Esperar até as 20h de verdade demora; o atalho é adiantar o relógio do
aparelho:

1. **Configurações → Configurações adicionais → Data e hora** (no HyperOS
   pode estar em **Sistema**): desligue **"Definir hora automaticamente"**
   (e o fuso automático, se estiver ligado).
2. Ajuste a data/hora manual para o horário que o passo pedir
   (ex.: hoje às 19:58).
3. Feche o app (tire da lista de recentes) e espere passar do horário do
   lembrete.
4. **Ao terminar o passo, volte o horário automático ligado** e abra o app
   uma vez — isso recalcula os alarmes para os horários certos.

⚠️ **Cuidados com o relógio mexido — o que NÃO fazer:**

- **Não confirme check-in com o relógio adiantado**: ele grava a data errada
  e bagunça os testes seguintes (e a sua conta de teste).
- Não estranhe se login/sync reclamarem enquanto o relógio estiver errado:
  token tem validade por horário. Só observe a notificação.
- Não esqueça o horário automático desligado no fim: celular com relógio
  errado quebra outros apps também.

## Passos

### 1. Permissão concedida (primeiro login)

1. Desinstale o app ou limpe os dados dele
   (**Configurações → Apps → ProvaVida → Armazenamento → Limpar dados**).
   Isso simula o primeiro uso. ⚠️ Limpar dados apaga a sessão local; você
   vai precisar logar de novo — use sua conta de teste.
2. Abra o app e faça login.
3. **Esperado:** aparece um aviso explicando o lembrete das 20h
   ("Lembretes de check-in", botão **Entendi**); ao tocar, o Android pede a
   permissão de notificações. Toque em **Permitir**.
4. **Esperado:** nenhum aviso extra depois disso; o app segue normal.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 2. Permissão negada (aviso único)

1. Repita a limpeza de dados do passo 1 e faça login de novo.
2. No pedido do Android, toque em **Não permitir**.
3. **Esperado:** aparece **uma vez** o aviso "Lembretes desativados",
   explicando onde ativar depois. O app continua funcionando normal.
4. Saia da conta (logoff) e logue de novo.
5. **Esperado:** **não** pede a permissão outra vez nem repete o aviso.
6. Ative a permissão na mão:
   **Configurações → Apps → ProvaVida → Notificações → Permitir**.
   Não precisa relogar: os lembretes voltam a aparecer sozinhos
   (confere no passo 3).

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 3. Lembrete das 20h sem check-in (app fechado)

Pré-condição: logado, permissão concedida, **sem check-in hoje**.

1. Use o atalho do relógio: ajuste para **hoje às 19:58**.
2. Feche o app (tire da lista de recentes). **Não** use "Forçar parada"
   nas configurações — forçar parada cancela os alarmes até abrir o app
   de novo (regra do Android) e invalida o teste.
3. Espere passar das 20h sem abrir o app.
4. **Esperado:** notificação título **"ProvaVida"**, corpo *"Você ainda não
   fez seu check-in de hoje. Toque para confirmar que está tudo bem."*
   Anote a hora real em que apareceu: ______ (atraso: ______ min)
5. Volte o horário automático e abra o app uma vez.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 4. Toque na notificação abre o check-in

1. Com a notificação do passo 3 ainda na bandeja (ou repita o passo 3),
   toque nela.
2. **Esperado:** o app abre **na tela de check-in** (já logado).
   ⚠️ Não confirme o check-in se o relógio ainda estiver adiantado.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 5. Com check-in feito, não toca

1. Com o relógio normal (automático), faça o check-in de hoje no app.
2. Use o atalho: ajuste para **hoje às 19:58**, feche o app, espere passar
   das 20h.
3. **Esperado:** **nenhuma** notificação das 20h hoje.
4. Volte o horário automático e abra o app uma vez.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 6. Lembrete das 21h do segundo dia (D+2)

Pré-condição: último check-in foi anteontem em relação à data do teste —
o jeito prático é usar o atalho em duas etapas, **sem confirmar check-in
com o relógio mexido**:

1. Anote a data do seu último check-in real: ______ (esse é o D).
2. Ajuste o relógio para **D+2 às 20:58** (ex.: check-in segunda → ajuste
   para quarta 20:58). Feche o app.
3. Espere passar das 21h.
4. **Esperado:** notificação título **"ProvaVida"**, corpo *"Faz 2 dias sem
   check-in. Faça o seu agora; se não fizer até amanhã, seu contato de
   emergência será avisado."*
   Anote a hora real: ______ (atraso: ______ min)
   - Observação: às 20h desse mesmo dia D+2 o lembrete diário também deve
     ter aparecido se você já estava com o relógio adiantado antes das 20h;
     isso é o comportamento certo, não duplicidade.
5. Volte o horário automático e abra o app uma vez.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 7. Reboot reagenda

1. Logado, sem check-in hoje, permissão concedida.
2. Use o atalho: ajuste para **hoje às 19:55**.
3. **Reinicie o celular** (segurar botão de energia → Reiniciar).
   ⚠️ Não abra o app depois que ele ligar.
4. Espere passar das 20h.
5. **Esperado:** a notificação das 20h aparece mesmo sem abrir o app
   depois do reboot.
6. Volte o horário automático e abra o app uma vez.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 8. Logoff cancela

1. Logado, sem check-in hoje. Faça **logoff** no app.
2. Use o atalho: ajuste para **hoje às 19:58**, feche o app, espere passar
   das 20h.
3. **Esperado:** **nenhuma** notificação (sem usuário logado, sem lembrete).
4. Volte o horário automático.

Resultado: ☐ passou ☐ falhou — observação: ______________________

### 9. Atraso do HyperOS (medição)

Junte os atrasos anotados nos passos 3, 6 e 7:

| Passo | Horário do lembrete | Hora real | Atraso |
|---|---|---|---|
| 3 (20h) | 20:00 | | |
| 6 (21h D+2) | 21:00 | | |
| 7 (20h pós-reboot) | 20:00 | | |

- Atraso de **poucos minutos**: aceitável, é o desenho (alarme inexato).
- Atraso **grande** (ex.: meia hora ou mais) ou lembrete que **não veio**:
  registrar aqui e decidir com o Carlos a orientação de bateria do app
  (ex.: **Configurações → Apps → ProvaVida → Bateria → Sem restrições**)
  antes de fechar a fase. Não mude essa configuração antes de medir —
  primeiro o número, depois a decisão.

Resultado: ☐ atraso aceitável ☐ atraso grande/ausente — decisão: ______

## Registro final

- Data da execução: ____________
- Versão/commit testado: ____________
- Passos aprovados: ____ de 9
- Observações gerais: ____________________________________________

> Depois de preencher, commitar este arquivo com o resultado (ou passar os
> números no chat que a gente registra) e só então marcar a task 6.4 como
> concluída no `tasks.md`.
