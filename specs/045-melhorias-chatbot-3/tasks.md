# Tasks: Melhorias do assistente no WhatsApp, terceira rodada

**Input**: `specs/045-melhorias-chatbot-3/` (spec, plan, research, data-model, contracts)

**Tests**: pedidos pela constituição (Princípio VI): cada FR tem teste.

## Phase 1: Setup

- [x] T001 Branches `agenda` no hub-tarefas e `melhorias-045` no hub-whatsapp, a partir da main

## Phase 2: Foundational

- [x] T002 [P] Colunas `UsoIa.Falhas` e `Mensagem.TranscricaoMs` em `hub-whatsapp/src/Plugin/Dados/Banco.cs` (data-model.md: `whatsapp_uso_ia.Falhas`, `whatsapp_mensagens.TranscricaoMs`)

## Phase 3: User Story 1 - Agenda (P1)

**Independent test**: a agenda de amanhã sai com 1 consulta.

- [x] T003 [P] [US1] Testes de `tarefas_agenda` e `tarefas_obter` em `hub-tarefas/tests/Plugin.Tests/`
- [x] T004 [US1] `tarefas_agenda` e `tarefas_obter` em `hub-tarefas/src/Plugin/Mcp/TarefasMcpTools.cs` (contracts/ferramentas.md)
- [x] T005 [US1] Leituras permitidas e texto de instruções em `hub-whatsapp/src/Plugin/Hub/Ferramentas.cs` e `Conversa/Conversa.cs`

## Phase 4: User Story 2 - Falhas (P1)

- [x] T006 [P] [US2] Testes: IA que falha uma vez, duas vezes, e os 4 tipos de erro de gravação, em `hub-whatsapp/tests/Plugin.Tests/Spec045Tests.cs`
- [x] T007 [US2] Repetição da rodada e contagem `UsoIa.Falhas` em `Conversa/Laco.cs` e `Ia/Teto.cs` (data-model.md: `whatsapp_uso_ia.Falhas`)
- [x] T008 [US2] Classificação, repetição do erro técnico e textos em `Conversa/Conversa.cs` (`Executar`)

## Phase 5: User Story 3 - Áudio (P2)

- [x] T009 [P] [US3] Testes do corpo da transcrição (modelo e raciocínio) e de `TranscricaoMs`
- [x] T010 [US3] `WHATSAPP_IA_MODELO_AUDIO` em `Configuracao.cs` e o corpo em `Ia/ClienteIa.cs`
- [x] T011 [US3] Gravar `Mensagem.TranscricaoMs` e mostrar a média nas medidas (data-model.md: `whatsapp_mensagens.TranscricaoMs`)

## Phase 6: User Story 4 - Vários pedidos (P2)

- [x] T012 [P] [US4] Testes do lote: 2 itens, um falhando, mais de 3
- [x] T013 [US4] Laço devolve até 3 gravações em `Conversa/Laco.cs`
- [x] T014 [US4] Confirmação `lote`, resumo, assunto e execução em `Conversa/Conversa.cs` (data-model.md: `whatsapp_confirmacoes.Ferramenta`, `.Argumentos`, `.Resumo`, `.Resultado`)

## Phase 7: User Story 5 - Adiar (P2)

- [x] T015 [P] [US5] Testes de `adiar:` (+1 h passando da meia-noite, amanhã, aviso inexistente)
- [x] T016 [US5] Botões do lembrete em `Avisos/Avisos.cs` e o tratamento de `adiar:` em `Conversa/Conversa.cs` (contracts/whatsapp-meta.md)

## Phase 8: User Story 6 - Lista de tarefas (P3)

- [x] T017 [P] [US6] Testes: lista com ids `tarefa:`, escolha com botões, cada ação abrindo a confirmação, tarefa não encontrada
- [x] T018 [US6] Ferramenta local `whatsapp.tarefas_para_agir` em `Hub/Ferramentas.cs` e no laço
- [x] T019 [US6] `lista:tarefa:` e `tarefa:<id>:<acao>` em `Conversa/Conversa.cs`

## Phase 9: Polish

- [x] T020 [P] README do hub-whatsapp e do hub-tarefas
- [ ] T021 Testes em Linux com Postgres, também em modo invariante, e PRs nos dois plug-ins
- [ ] T022 `plugins.lock`, `specs/README.md`, `README.md` e `CLAUDE.md` no núcleo
- [ ] T023 (dono) Validar no celular pelo quickstart.md

## Dependencies

- O US1 (T004) vem antes do US6 (T019), que usa `tarefas_obter`. O resto é independente.
- O T002 vem antes do T007 e do T011.

## Notas da implementação

- hub-tarefas `6c91a40` (branch `agenda`): `tarefas_agenda` e `tarefas_obter`, 43 testes.
- hub-whatsapp, branch `melhorias-045`: 109 testes, 3 rodadas seguidas e no modo invariante.
  - O lote guarda `{"itens":[…]}`.
  - Arquivo e desfazer ficam fora do lote: têm preparo próprio na confirmação.
- A falha da IA conta as duas chamadas quando as duas voltam nulas.
- O resumo da manhã também usa a repetição.
- Os botões *+1 hora* e *Amanhã* de dois toques seguidos são o mesmo item: o segundo troca o primeiro.

## Implementation Strategy

US1 e US2 primeiro (P1), depois US3 a US5, e por último o US6. Um PR por plug-in no fim.
