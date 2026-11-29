# Tasks: Melhorias do assistente do hub no WhatsApp

**Input**: os documentos em `specs/042-melhorias-chatbot/`: plan, research, data-model, contracts e quickstart.

**Organização**: as tarefas seguem as histórias da spec. Os testes entram porque a constituição (Princípio V) e a CI
pedem.

**Onde fica cada código**:
- Os caminhos que começam com `hub-whatsapp/` são desse repositório (`src/Plugin/` e `tests/Plugin.Tests/`).
- Os que começam com `hub-tarefas/` são do plug-in de tarefas.
- Os outros caminhos são do núcleo.

## Phase 1: Setup

- [X] T001 Variável `WHATSAPP_IA_TETO` (padrão 200):
  - leitura em `Configuracao.Carregar` (`hub-whatsapp/src/Plugin/Configuracao.cs`);
  - documentação na lista do `whatsapp.env` em `DEPLOY.md`, passo 10.

## Phase 2: Foundational

- [X] T002 Modelo de dados em `hub-whatsapp/src/Plugin/Dados/Banco.cs` (data-model.md), criado pelo `Esquema.Garantir`:
  - colunas `Mensagem.referencia` (id do botão ou da mídia) e `Confirmacao.com_botoes`;
  - entidades `UsoIa` (`dia`, `chamadas`) e `Preferencia` (`chave`, `valor`, `atualizada_em`), com o prefixo
    `whatsapp_`;
  - o teste `Tabelas_so_com_o_prefixo_do_manifesto` continua passando.
- [X] T003 `IEnvioMeta` ampliado em `hub-whatsapp/src/Plugin/Meta/Meta.cs`:
  - `Lida(wamid)`, `Botoes(texto, para, botões)` e `BaixarMidia(midiaId)` ([whatsapp-meta.md](contracts/whatsapp-meta.md));
  - o `EnvioFalso` dos testes acompanha as assinaturas novas.

## Phase 3: User Story 1, experiência no WhatsApp (P1) 🎯 MVP

**Goal**: a mensagem fica lida e com "digitando…", as confirmações vêm com botões, o envio resiste a falhas
temporárias e o contexto da IA só tem o que foi entregue.

**Independent Test**: quickstart, linhas 1 a 3, e os testes abaixo.

- [X] T004 [P] [US1] Testes em `hub-whatsapp/tests/Plugin.Tests/`:
  - a mensagem do dono chama `Lida` antes da IA;
  - a confirmação sai com botões;
  - `conf:<id>:gravar` grava uma vez, e um segundo toque e a confirmação vencida não gravam;
  - `conf:<id>:cancelar` cancela;
  - um botão de confirmação antiga não grava;
  - uma falha temporária repete e entrega uma vez, e uma falha definitiva não repete;
  - o histórico não traz a resposta `falhou`.
- [X] T005 [US1] `Lida` com `typing_indicator`, chamada pelo `Processador` antes do `Atendente`, num envio que não
  bloqueia a resposta. Falha vira `Warning` com o código (R1).
- [X] T006 [US1] `Evento.Ler` passa a reconhecer `interactive.button_reply`, que vira `Mensagem` do tipo `button`, e
  guarda o id do botão para o `Atendente` (R2).
- [X] T007 [US1] `Atendente.PedirConfirmacao` envia com botões (`com_botoes = true`) e trata `conf:<id>:gravar` e
  `conf:<id>:cancelar` contra a confirmação aberta (`Confirmacao.com_botoes`, `Confirmacao.usada_em` e
  `Confirmacao.expira_em` do data-model.md). O texto da confirmação passa a citar o botão *Gravar* e o SIM (conversa.md).
- [X] T008 [US1] Nova tentativa no `EnvioMetaHttp` (R3): até 2 vezes, com espera de 1 s e depois 3 s, só para as
  falhas temporárias da tabela do contrato, e prazo de 10 s.
- [X] T009 [US1] `Atendente.Historico` só com as enviadas em `enviada`, `entregue` ou `lida` (R4,
  `Mensagem.situacao`).

**Checkpoint**: PR no `hub-whatsapp`, versão nova no `plugins.lock` e o quickstart, linhas 1 a 3, no celular.

## Phase 4: User Story 2, respostas encadeadas e teto (P2)

**Goal**: perguntas de duas etapas trazem o conteúdo, "oi" responde numa chamada, e o gasto diário tem teto.

**Independent Test**: quickstart, linhas 4 e 5, e a seção do teto.

- [X] T010 [P] [US2] Testes:
  - o laço faz busca e depois leitura em duas rodadas;
  - ferramenta fora da lista recusada sem execução;
  - gravação no laço vira confirmação com botões;
  - "oi" responde com uma chamada só;
  - o limite de 3 rodadas responde com o aviso de resposta incompleta;
  - teto atingido dá o aviso e os comandos sem IA seguem;
  - resposta 400 sem ferramentas volta ao fluxo JSON da 041.
- [X] T011 [US2] `hub-whatsapp/src/Plugin/Ia/ClienteIa.cs`: `Conversar(sistema, mensagens, ferramentas)` para a
  OpenRouter (`tools` e `tool_calls`) e a Anthropic (`tools` e `tool_use`), devolvendo texto ou chamadas
  ([ia-ferramentas.md](contracts/ia-ferramentas.md)). A `IaFalsa` dos testes ganha respostas com chamadas.
- [X] T012 [US2] `hub-whatsapp/src/Plugin/Conversa/Laco.cs`, lógica pura:
  - converte o catálogo em ferramentas (`.` ↔ `__` por tabela);
  - roda até 3 rodadas de até 3 chamadas, conferindo cada uma com `Permitidas` e `Intencao.ConferirArgumentos`;
  - limita os resultados a 8 KB, sem segredos, marcados como dados.
- [X] T013 [US2] `Atendente.ComIa` passa a usar o `Laco`. A gravação no laço abre confirmação com botões, com o resumo
  montado pelo plug-in. O fluxo JSON da 041 fica só como volta (R5 e R6).
- [X] T014 [US2] `hub-whatsapp/src/Plugin/Ia/Teto.cs`:
  - `Consumir()`, com incremento atômico em `whatsapp_uso_ia` (`UsoIa.dia` e `UsoIa.chamadas` do data-model.md);
  - chamado antes de toda chamada à IA;
  - aviso com a hora da virada;
  - a `Limpeza` apaga os dias com mais de 30 dias (R7).
- [X] T015 [US2] Tela do plug-in: o uso de IA do dia contra o teto, no `/whatsapp/api/painel` e no `wwwroot/index.html`,
  com os componentes que já existem.

**Checkpoint**: PR no `hub-whatsapp`, versão nova no `plugins.lock` e o quickstart, linhas 4 e 5, no celular.

## Phase 5: User Story 3, voz, tarefas e resumo da manhã (P3)

**Goal**: áudio vira texto, tarefa é criada com *Gravar*, e o resumo chega às 7h com a janela aberta.

**Independent Test**: quickstart, linhas 6 a 9.

- [X] T016 [P] [US3] Testes:
  - áudio transcrito vira texto com "🎙️ Entendi:";
  - áudio grande, outro tipo ou falha de transcrição recebem a explicação, sem nada executado;
  - a transcrição passa pela limpeza de segredos;
  - "resumo liga", "resumo desliga" e "resumo";
  - às 7h com a janela aberta sai uma vez, e com a janela fechada não sai e grava o motivo;
  - o resumo de tarefa na confirmação traz o título e a data.
- [X] T017 [US3] Voz (R8):
  - `Evento.Ler` guarda o `audio.id` em `Mensagem.referencia`;
  - o `Processador` baixa até 2 MB, chama `ClienteIa.Transcrever` (OpenRouter `input_audio`; Anthropic → sem
    suporte), limpa segredos e grava a transcrição em `Mensagem.texto`, com o tipo `audio`;
  - o `byte[]` é descartado e `referencia` volta a nulo.
- [X] T018 [P] [US3] `hub-tarefas/`: ferramenta MCP `tarefas_criar`, com testes, conforme
  [tarefas-criar.md](contracts/tarefas-criar.md). É um PR próprio, com versão nova no `plugins.lock`.
- [X] T019 [US3] No `hub-whatsapp`, o resumo da confirmação de `tarefas.tarefas_criar` passa a ser `tarefa "<título>"
  para <dd/mm>`, e a `ajuda` cita tarefas.
- [X] T020 [US3] Resumo da manhã (R10):
  - comandos `resumo`, `resumo liga` e `resumo desliga` em `Comandos` (`Preferencia.valor` do data-model.md);
  - `BackgroundService` `ResumoDaManha` em `hub-whatsapp/src/Plugin/Meta/`, que acorda a cada minuto e envia entre
    07:00 e 07:59 de Brasília só com a janela aberta. A regra de quando enviar fica numa função pura com teste;
  - a tela mostra o estado e o último motivo.

**Checkpoint**: PRs no `hub-tarefas` e no `hub-whatsapp`, as duas versões no `plugins.lock` e o quickstart, linhas
6 a 9, no celular.

## Phase 6: Polish

- [X] T021 Varredura de segredos do quickstart no banco e no log, incluindo uma transcrição, e a memória do contêiner
  com o laço e um áudio (abaixo de 256 MB).
  - 2026-11-29: zero ocorrências no banco (com 2 transcrições reais) e nos logs do `whatsapp` e do `tarefas` em 12 h.
    O `whatsapp` ficou entre 102 e 131 MB, de 256 MB.
  - Validado no celular: lida e digitando, botões, voz, respostas longas, consultas e avisos da vigia por texto.
  - Correções que o uso real pediu:
    - resposta da IA cortada no meio: `max_tokens` 4.096 e raciocínio curto (hub-whatsapp#9);
    - prazo do `tarefas_criar` sem fuso, recusado pelo Postgres: vai em UTC (hub-tarefas#4);
    - IA que fingia confirmação em texto para editar uma tarefa: `tarefas_editar` (hub-tarefas#5), edição com
      botões e uma trava contra "responda SIM" sem ferramenta (hub-whatsapp#10).
- [X] T022 Status da 042 em `specs/README.md`, a ajuda do plug-in, o `DEPLOY.md` e as tarefas marcadas aqui.

## Dependencies

- A Phase 2 (T002 e T003) vem antes de tudo.
- A US1 é o MVP e sai sozinha.
- A US2 usa os botões da US1 para a gravação dentro do laço.
- Na US3, a voz e o resumo usam o laço da US2. O T018 (`hub-tarefas`) é independente e pode correr em paralelo
  desde o começo.

## Implementation Strategy

1. **Entrega 1**: T001 a T009. PR no `hub-whatsapp` e `plugins.lock`.
2. **Entrega 2**: T010 a T015.
3. **Entrega 3**: T016 a T020, com o T018 num PR próprio no `hub-tarefas`.
4. **Fechamento**: T021 e T022.
