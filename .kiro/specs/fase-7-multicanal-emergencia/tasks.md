# Tasks — Fase 7: Notificações Multicanal (Contato de Emergência)

> Numeração do `docs/Cronograma.md` mantida (7.1–7.7), sem remapeamento.
> Regra: a reaproveitada do `backup-original` por decisão do Carlos
> (2026-12-31) — detecção diária 20h50 America/Sao_Paulo, 48h sem check-in,
> heartbeat de 24h suspende, aviso ao usuário + janela de graça de 6h, só
> então o contato é acionado. Provedor fechado: Twilio (WhatsApp/SMS/voz) +
> Gmail SMTP (e-mail). Textos aprovados no RF-706.
>
> Spec **APROVADO por Carlos em 2026-12-31** (19:21 -03), incluindo os
> canais do aviso da camada 2 (RF-702.3: e-mail + WhatsApp). Contratar conta Twilio, registrar
> número/template do WhatsApp e cadastrar credenciais na VM são passos do
> Carlos, fora do código — nenhuma task abaixo contrata nada nem cria conta.
>
> Cada task é implementável e testável separadamente, nesta ordem, em branch
> a partir de `dev-refatoracao`. Merge é do Carlos. Nenhum teste automatizado
> envia mensagem real nem gasta crédito (RF-708.4).

## 7.1 — Integração e-mail (Gmail SMTP)

- [x] `IEmailEmergenciaService` na Api.Application (resultado tipado, sem
      exceção para falha de provedor) + implementação desativada (devolve
      `desativado`) registrada quando não há credencial
- [x] Implementação SMTP na Api.Infrastructure (Gmail com App Password),
      lendo `EMAIL_*` do ambiente, timeout próprio, sem logar credencial nem
      corpo da mensagem
- [x] Templates de e-mail nas constantes: contato (assunto aprovado no
      RF-706 + corpo longo), retorno e aviso da camada 2 ao usuário
- [x] Testes com fake: sucesso, falha do provedor, canal desativado sem rede
- **Aceite:** Build & Test verde; subir a API sem `EMAIL_*` não quebra nada

## 7.2 — Integração WhatsApp (Twilio)

- [ ] Pré-requisito fora do código (Carlos), **começar cedo**: conta Twilio,
      número registrado no WhatsApp Business e **template aprovado pela
      Meta** para mensagem iniciada pela empresa (contato; e usuário, se a
      camada 2 usar WhatsApp) — aprovação pode levar dias (RF-708.5)
- [x] `IWhatsAppEmergenciaService` + implementação desativada, mesmo padrão
      da 7.1
- [x] Implementação Twilio com o template aprovado (variáveis posicionais
      mapeadas dos textos do RF-706: acionamento {{1}}/{{2}} = nome, retorno
      {{1}} = nome e {{2}} = data, aviso ao usuário sem variáveis — o texto
      aprovado do acionamento não cita a data, só o e-mail cita); nome/ID do
      template entra por configuração `TWILIO_WHATSAPP_TEMPLATE_*` quando a
      aprovação existir (leitura declarada: não junto às constantes, porque
      o ID ainda não existe); texto idêntico ao aprovado no RF-706, registrado
      em `TemplatesWhatsAppEmergencia` para conferir contra o template da Meta
- [x] Normalização do telefone para E.164 (`+55` + DDD + número), testada
- [x] Testes com fake: sucesso, número inválido, canal desativado
- **Aceite:** Build & Test verde; nenhum envio real em teste

## 7.3 — Integração SMS (Twilio)

- [x] `ISmsEmergenciaService` + implementação desativada, mesmo padrão
      (só contato: acionamento + retorno; aviso ao usuário é e-mail +
      WhatsApp, RF-702.3)
- [x] Implementação Twilio com o texto curto aprovado no RF-706 (contar
      caracteres/segmentos e declarar se passar de um segmento) —
      declarado: acentos forçam UCS-2 (70/67 caracteres por segmento);
      acionamento ~200 caracteres = 3 segmentos, retorno ~90 = 2
      segmentos; texto aprovado mantido literal
- [x] Reaproveitar a normalização E.164 da 7.2
- [x] Testes com fake: sucesso, falha, canal desativado
- **Aceite:** Build & Test verde; nenhum envio real em teste

## 7.4 — Integração ligação de voz (Twilio, só fallback)

- [x] `ILigacaoEmergenciaService` + implementação desativada, mesmo padrão
- [x] Implementação Twilio: TTS com o texto de voz do RF-706 lido duas
      vezes, sem menu interativo; resultado distingue atendida / não
      atendida (incl. caixa postal) / falha do provedor
  - Leitura declarada (7.4): TwiML inline (`Say` pt-BR, `loop="2"`, nome
    escapado como XML), sem SDK (API HTTP Calls, HttpClient da BCL);
    desfecho por consulta periódica da ligação até estado final, com
    `MachineDetection=DetectMessageEnd` para a caixa postal gravar a
    mensagem e `answered_by` distinguir pessoa de caixa postal/fax sem
    webhook; remetente por `TWILIO_VOICE_FROM`
- [x] Até 2 tentativas espaçadas por acionamento (RF-703.2) — o agendamento
      da 2ª é da 7.5; aqui, a chamada em si e seu resultado tipado
- [x] Testes com fake: atendida, não atendida, falha, canal desativado
- **Aceite:** Build & Test verde; nenhuma ligação real em teste

## 7.5 — Worker de episódios (regra do backup-original)

- [x] Migration **V006** `notificacoes_emergencia`: linha de estado do
      episódio + linhas de tentativa, unicidade
      `(usuario_id, data_ultimo_checkin, tipo, canal, tentativa)`, cascade
      na exclusão da conta, índices do design
- [x] Consulta de detecção: D até anteontem ou conta 48h+ sem check-in;
      traz usuário, contato, último heartbeat e estado do episódio; episódio
      `disparado` com canal entregue fica fora, sem entrega volta para
      repetição (RF-704.1/704.2)
- [x] Serviço de episódios na Api.Application, máquina de estados do
      backup: camada 1 heartbeat 24h suspende (`heartbeat_ativo`, reavalia
      todo dia); camada 2 avisa o usuário por e-mail + WhatsApp (RF-702.3)
      e abre janela de 6h (`aguardando_resposta`); expiração com check-in na
      janela cancela (`cancelado`), heartbeat na janela não cancela; sem
      check-in aciona o contato (`disparado`)
- [x] Acionamento: insere a linha de tentativa antes de enviar (trava de
      idempotência), e-mail + WhatsApp + SMS em paralelo com timeout por
      canal, ligação só se os três falharem, 2ª tentativa de ligação
      agendada (`proxima_tentativa_em`), resultado de cada tentativa
      registrado
- [x] Aviso de retorno (RF-705): gatilho no check-in/sync que chega ao
      servidor, uma vez por episódio, canais que funcionaram, best-effort
      fora do caminho crítico + pendência coberta pelo ciclo do worker
- [x] `NotificacaoMulticanalEmergenciaWorker` (BackgroundService, sem
      Hangfire — justificativa no design) em Api.Infrastructure: próximo
      evento = detecção 20h50 America/Sao_Paulo, janela expirada ou retry
      vencido; recuperação completa ao subir; escopo por ciclo; falha por
      usuário não derruba o ciclo
- [x] Testes da matriz completa do design com relógio injetado e fakes de
      canal; integração da unicidade, das transições de estado e do cascade
  - Leituras declaradas (7.5): marca da última detecção em tabela própria
    (`notificacoes_emergencia_worker_estado`, mesma migration V006) para a
    recuperação saber se a detecção de hoje já rodou — sem registro ou com
    a última antes de ontem, a detecção roda na subida; última ontem espera
    as 20h50 de hoje. Repetição RF-704.2 e retorno que falhou em tudo só
    repetem no dia seguinte (mesmo dia não reenvia). Retorno com um canal
    entregue não repete nos canais que falharam. Ligação atendida não gera
    aviso de retorno por voz. Timeout por canal é o da implementação de
    cada canal (30s; ligação 180s). Gatilho de retorno em segundo plano
    com escopo próprio a partir de POST /checkins e POST /sync.
- **Aceite:** Build & Test verde com os testes novos ativos; worker sobe com
  todos os canais desativados sem enviar nada; nenhum episódio duplica em
  ciclos repetidos

## 7.6 — Registro de notificações (histórico consultável)

- [x] Repositório de leitura do histórico: por usuário, por período, por
      episódio e estado — base para o dashboard de notificações da Fase 8
  - Leitura declarada (7.6): `IHistoricoNotificacoesEmergenciaRepository`
    (mesma implementação PostgreSQL da 7.5), filtro combinável
    usuário/período (`criado_em`, fim exclusivo)/episódio D/estado atual
    do episódio (traz o episódio inteiro), ordem mais recente primeiro
    com desempate determinístico, limite padrão 200 (teto 500) +
    deslocamento. Sem endpoint nem tela nesta task — quem expõe é o
    dashboard da Fase 8, com a autorização dela; destino sai mascarado
    da consulta, sem corpo de mensagem (RF-704.5)
- [x] Garantir que toda tentativa das tasks 7.1–7.5 grava linha completa
      (tipo, canal, tentativa, destino, status, id do provedor, erro sem
      segredo) — revisar contra RF-704.4
  - Revisado (7.6): todo envio passa por `EnviarComRegistroAsync`
    (insere `tentando` com destino antes, atualiza status/provedor/erro
    depois); nenhuma lacuna encontrada. Limite honesto: a linha de
    estado guarda só o estado atual do episódio (transições sobrescrevem,
    com `criado_em`/`atualizado_em`), não a linha do tempo das transições
- [x] Testes das consultas de histórico
- **Aceite:** histórico responde "quem foi detectado/suspenso/avisado/
  acionado, quando, por quais canais e com que resultado" só com o banco,
  sem depender de log

## 7.7 — Testes finais + teste real controlado

- [x] Revisar cobertura RF-701 a RF-708 contra código e testes, fechar
      lacunas fecháveis sem provedor real, matriz RF × prova neste arquivo
  - Revisado (7.7): nenhuma divergência de código encontrada. Lacunas de
    prova fechadas com 3 testes novos em
    `EpisodiosEmergenciaServiceTests`: camada 2 com canais desativados
    abre a janela mesmo assim (RF-702.2/708.2), tentativa já registrada
    ('tentando' de processo morto) não reenvia o canal (RF-704.3) e
    repetição usa contato alterado no meio do episódio (RF-707.3).
    Matriz RF × prova abaixo
- [x] Roteiro de teste real controlado registrado junto ao spec, executado
      **com o próprio Carlos como usuário e contato de emergência** antes de
      qualquer terceiro: conta de teste sem check-in até a detecção (ou
      ambiente/relógio de teste equivalente, declarado), conferir suspensão
      por heartbeat, aviso da camada 2, cancelamento com check-in na janela,
      acionamento nos três canais, forçar falha dos três para ouvir a
      ligação, aviso de retorno, histórico gravado e custo real debitado no
      Twilio
  - Roteiro em `roteiro-teste-real-controlado.md` (nesta pasta): sem
    botão de forçar episódio no produto — atalho declarado é recuar o
    check-in da conta de teste no banco (com os cuidados escritos) ou
    esperar os 2 dias de verdade
- [ ] **Executar o roteiro real (Carlos)** e registrar resultado e custo por
      acionamento antes de considerar a fase pronta para terceiros
- **Aceite:** roteiro executado e registrado; fase só fecha com o teste dele

### Matriz RF × prova (revisão da 7.7)

| RF | Prova (teste/classe) |
|---|---|
| 701.1 elegível D anteontem | `Deteccao_ElegivelSemHeartbeat_AvisaUsuarioEAbreJanela`; integração `Deteccao_ElegivelAnteontem_ForaOntemEDisparadoComEntrega` |
| 701.2 nunca check-in, conta 48h+ | `Deteccao_NuncaFezCheckinConta48h_AvisaUsuario` + `...ContaNova_NaoAbreEpisodio`; integração `Deteccao_NuncaFezCheckin_SoComConta48h` |
| 701.3 check-in ontem/hoje fora | `Deteccao_CheckinOntem_NaoAbreEpisodio` |
| 701.4 falso alarme offline | Limite declarado no spec; mitigação provada por RF-705 (retorno) e texto RF-706 |
| 701.5 conta excluída | Integração `ExcluirConta_CascadeApagaNotificacoes` |
| 701.6 recuperação pós-queda | `DeteccaoDevida_RecuperacaoAposQueda` (teoria), `Ciclo_DeteccaoPerdida_RodaNaSubida`; integração `UltimaDeteccao_RegistraERecupera` |
| 702.1 heartbeat suspende/reavalia | `Deteccao_HeartbeatRecente_SuspendeSemAvisar`, `Deteccao_HeartbeatParouDeVir_AndaParaCamada2NoDiaSeguinte` |
| 702.2 aviso uma vez + janela 6h | `Deteccao_ElegivelSemHeartbeat...` (janela), `Deteccao_Repetida_NaoDuplicaAviso`, `Deteccao_Camada2CanaisDesativados_AbreJanelaMesmoAssim` (7.7) |
| 702.3 canais do aviso | `Email/WhatsAppEmergenciaServiceTests.AvisoUsuario_*`; SMS/voz sem método de aviso (interface) |
| 702.4 só check-in cancela | `JanelaExpirada_ComCheckinNaJanela_CancelaSemAcionar`, `JanelaExpirada_HeartbeatNaJanela_NaoCancela` |
| 702.5 expirou aciona | `JanelaExpirada_SemCheckin_AcionaTresCanaisSemLigar` |
| 703.1 três em paralelo | `EpisodiosEmergenciaService.AcionarContatoAsync` (`Task.WhenAll`); textos em `Templates*_Emergencia` testados literais |
| 703.2 fallback ligação ×2 | `Acionamento_TresFalham_LigaEAgendaSegundaTentativa`, `...LigacaoAtendida_NaoAgendaRetry`, `RetryLigacao_SegundaTentativa_NaoAgendaTerceira`, `RetryLigacao_UsuarioVoltou_NaoLiga`; canal em `LigacaoEmergenciaServiceTests` (atendida/caixa postal/TTS ×2) |
| 703.3 um entregou, não liga | `Acionamento_UmCanalFalha_NaoLiga` |
| 703.4 falha registrada, sem reenvio | Tentativas gravadas nos testes de acionamento; histórico 7.6 |
| 703.5 contato sem WhatsApp | Canal falha isolado (`Acionamento_ComDestinoInvalido_DeveFalharSemTocarRede` nos canais); ligação usa o mesmo número (`LigarParaContatoAsync`) |
| 704.1 uma vez por episódio | `Deteccao_DisparadoComEntrega_NuncaRepete` |
| 704.2 repete só sem entrega | `Deteccao_DisparadoSemEntrega_RepeticaoNoDiaSeguinte`, `...JaTentouHoje_NaoRepete` |
| 704.3 unicidade no banco | Integração `Tentativa_MesmaChave_DuplicidadeSeguradaPelaUnicidade`; `Acionamento_TentativaJaRegistrada_NaoReenviaCanal` (7.7) |
| 704.4 registro completo | Revisão 7.6 (`EnviarComRegistroAsync`); integração `Historico_PorUsuario_IsolaEDevolveCamposCompletos` |
| 704.5 sem corpo da mensagem | Colunas da V006 (sem corpo); histórico devolve destino mascarado |
| 705 retorno uma vez, canais certos | `Retorno_SoCanaisQueFuncionaram_UmaVez`, `Retorno_SemAcionamento_NaoEnvia`, `Retorno_FalhouHoje_NaoRepeteNoMesmoDia`; integração `RetornoPendente_SoComEntregaEUsuarioDeVolta` |
| 706 textos literais | `Templates_DevemSerOsTextosAprovadosLiterais` (WhatsApp/SMS), e-mail e voz nos testes de canal |
| 707.1 destino inválido isolado | Testes `...DestinoInvalido...` dos quatro canais + `TelefoneE164` |
| 707.2 não adivinhar dado | `Normalizar_ComNumeroInvalido_DeveRecusar` (outro país, sem 9, DDD inválido) |
| 707.3 contato novo na próxima | `Repeticao_ContatoAlteradoNoMeioDoEpisodio_UsaDadosNovos` (7.7) |
| 708.1 segredos só em ambiente | `*Options` lendo `EMAIL_*`/`TWILIO_*`; log com destino mascarado testado nos canais |
| 708.2 desativado sem derrubar | `Desativado_*` nos quatro canais, `Options_SemVariaveis_*`, `Acionamento_CanaisDesativados_RegistraDesativadoSemEnviar` |
| 708.3 custo | Desenho (uma vez, fallback) + SMS 3/2 segmentos declarado (7.3); custo real só no teste do Carlos |
| 708.4 nenhum envio real em teste | Todos os testes com fakes de transporte/canal |
| 708.5 template Meta | Pré-requisito do Carlos (7.2, segue aberto); código nasce desativado sem template |

O que a revisão **não** prova (só o teste real prova): Twilio/Gmail
aceitando de verdade, template aprovado, ligação atendida/caixa postal
real, e-mail fora do spam, custo debitado.
