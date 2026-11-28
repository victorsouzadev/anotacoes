# Tasks: Extrair as ferramentas em uso

## Phase 2: Foundational

- [X] T001 `RelogioDoHub` no SDK (032) substituindo `FinancasClock` em Dieta, Tarefas e Finanças, com testes (SDK 1.3.0; o núcleo segue com FinancasClock até cada extração)
- [X] T002 `POST /api/core/segredos/recifrar` no núcleo (uma vez por linha, token de serviço), com testes
- [X] T003 [P] URLs base configuráveis nos apps Android (`mobile/dieta`, `mobile/app`), ainda apontando para as rotas atuais (já existia: endereço do servidor nas configurações dos dois apps; os plug-ins mantêm /api/dieta e /api/tasks)

## Phase 3: User Story 1 - Dieta (P1) 🎯 MVP

- [X] T004 [US1] Criar `hub-dieta` (usuário); mover `DietaEndpoints`, `DietaIaEndpoints`, `Services/Dieta`, `DietaMcpTools`, tela `dieta`, testes e `mobile/dieta` (Gradle próprio)
- [X] T005 [US1] `DietaDb` (`dieta_*`, base), `plugin.json` com `/api/dieta`, `/api/mcp/dieta`, `/dieta`; IA do núcleo
- [X] T006 [US1] Ensaio, deploy, conferência (quickstart); remover do núcleo, inclusive `android-dieta.yml`

## Phase 4: User Story 2 - Tarefas (P1)

- [x] T007 [US2] Criar `hub-tarefas`; mover `TasksEndpoints`, `TarefasMcpTools`, telas `tasks`, testes e `mobile/app`
- [x] T008 [US2] `TarefasDb` (`tasks_*`, base), rotas legadas `/api/tasks`, `/api/mcp/tarefas`, `/tasks`
- [x] T009 [US2] Ensaio, deploy, conferência; remover do núcleo

## Phase 5: User Story 3 - Anotação (P2)

- [x] T010 [US3] Criar `hub-anotacao`; mover `AnotacaoEndpoints`, `Services/Anotacao`, tela; `dados: ["/anotacao"]`; rotas `/api/anotacao`, `/anotacao`
- [x] T011 [US3] Ensaio, deploy, conferência; remover do núcleo

## Phase 6: User Story 4 - Finanças (P2)

- [X] T012 [US4] Criar `hub-financas`; mover Finanças, Orçamento, Meta, Planejamento, ChatFinanceiro, AUVP, `FinancasMcpTools`, tela e testes
- [X] T013 [US4] `FinancasDb` (`financas_*` + `configuracoes_auvp`, base); recifrar AUVP na primeira subida (T002)
- [x] T014 [US4] Ensaio com totais do painel; deploy; conferência; remover do núcleo

## Phase 7: User Story 5 - Notas (P3)

- [x] T015 [US5] Levar o e2e de sincronização (lixeira, tags, celular) para Playwright na CI, ainda no núcleo, e deixar verde
- [x] T016 [US5] Criar `hub-notas`; mover endpoints de notas, pastas, links, `Services/Lixeira`, telas `notes`/`editor`, `shared/pdf.ts`, `shared/heic.ts`, testes e e2e
- [x] T017 [US5] `NotasDb` (`notes`, `folders`, `note_shares` como legadas, base); rotas `/api/notes`, `/api/folders`, `/notes`, `/p/nota`; worker da lixeira só no plug-in
- [x] T018 [US5] Ensaio com edição offline atravessando o deploy; deploy; conferência; remover do núcleo

## Phase 8: Polish

- [x] T019 [P] Atualizar as retroativas 002–005, 012 e as evoluções 015–024 (onde o código mora), README, `DEPLOY.md`, constituição (tabela de restrições)
- [x] T020 Conferir SC-004 (tamanho do `Notas.Api`): em 21/11/2026, 5.782 linhas de código sem as migrações (8,6% das ~67 mil) e 61.827 com elas. Com migrações o critério **não** fecha: quase tudo são os `*.Designer.cs` históricos (~2 mil linhas cada). Resolvido na spec 037: o núcleo ficou sem migrações e o `Notas.Api` tem 5.877 linhas contando tudo (8,8%).

- **2026-11-28**: T012 e T013 marcadas na conferência: o código de Finanças não está mais no núcleo e o `hub-financas` está no `plugins.lock`.
