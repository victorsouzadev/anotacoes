# Tasks: Aparelhos confiáveis

**Input**: Design documents from `/specs/043-aparelhos-confiaveis/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, quickstart.md

**Tests**: incluídos (Constituição, Princípio V: contrato novo ganha teste de integração; lógica pura ganha teste unitário).

## Phase 1: Setup

- [X] T001 Conferir que `backend/Notas.Api.Tests`, `frontend` e `pacotes/grafite-ui` rodam os testes antes da mudança (linha de base)

## Phase 2: Foundational (bloqueia todas as histórias)

- [X] T002 Criar a entidade `Aparelho` e mapear `core_aparelhos` em `backend/Notas.Api/Services/Auth/Aparelhos.cs` e `backend/Notas.Api/Data/AppDbContext.cs`, seguindo `data-model.md` (`core_aparelhos.Nome`, `core_aparelhos.Tipo`, `core_aparelhos.Hash`, `core_aparelhos.UsuarioId`); acrescentar `refresh_tokens.AparelhoId` (`data-model.md`)
- [X] T003 Selar a linha de aparelho (`data-model.md`, `core_aparelhos.Selo`) em `backend/Notas.Api/Auth/Selo.cs` (função e `SeloInterceptor`)
- [X] T004 [P] Função pura `NomeDeAparelho` (User-Agent → nome inicial, limite de `core_aparelhos.Nome` em `data-model.md`) em `backend/Notas.Api/Services/Auth/Aparelhos.cs`
- [X] T005 Serviço `Aparelhos` (criar com limite de 20, conferir credencial com selo e vencimento de 1 ano, revogar com troca do `core_aparelhos.Hash` e encerramento das sessões) em `backend/Notas.Api/Services/Auth/Aparelhos.cs`, registrado em `backend/Notas.Api/NotasApp.cs`

## Phase 3: User Story 1 - Entrar uma vez e o aparelho não pedir senha de novo (P1) 🎯 MVP

**Goal**: o aparelho recebe a credencial no login e refaz a sessão sozinho.

**Independent Test**: entrar, descartar a sessão e voltar a entrar só com a credencial.

- [X] T006 [US1] `aparelho` opcional em login e registro, `deviceToken` e `aparelho` na resposta só quando pedido, em `backend/Notas.Api/Dtos/Dtos.cs` e `backend/Notas.Api/Endpoints/AuthEndpoints.cs` (contracts/api.md)
- [X] T007 [US1] `POST /api/auth/aparelho` em `backend/Notas.Api/Endpoints/AparelhosEndpoints.cs`; `IssueTokens` com claim `apr` e `AparelhoId`, mantidos no `/refresh` (com `UltimoUso`), em `backend/Notas.Api/Endpoints/AuthEndpoints.cs`
- [X] T008 [US1] Reuso só derruba tudo quando o token foi rotacionado; `/logout` revoga o aparelho (pelo `deviceToken` ou pela sessão) em `backend/Notas.Api/Endpoints/AuthEndpoints.cs`
- [X] T009 [US1] Testes de integração em `backend/Notas.Api.Tests/AparelhosTests.cs`: login com e sem `aparelho`, troca, 60 dias parado, 1 ano parado, reuso não revoga aparelho, sair, linha sem selo, nome pelo User-Agent
- [X] T010 [US1] Web: guardar `notas.deviceToken`, pedir aparelho no login e no registro, recuperar pela credencial antes do login, sair revogando, em `frontend/src/app/core/auth.service.ts` (e guarda em `frontend/src/app/core/auth.guard.ts` se preciso), com teste em `frontend/src/app/core/auth.service.spec.ts`
- [X] T011 [P] [US1] Telas dos plug-ins: recuperação pela credencial em `pacotes/grafite-ui/token-plugin.js`, "Sair" revogando em `pacotes/grafite-ui/grafite-barra.js`, testes em `pacotes/grafite-ui/grafite-ui.test.js`, versão em `pacotes/grafite-ui/package.json`

## Phase 4: User Story 2 - Ver e revogar meus aparelhos (P1)

**Goal**: lista com nome, tipo, datas e o atual; renomear, revogar um, revogar os outros.

**Independent Test**: dois aparelhos; revogar um pelo outro e ver o revogado recusado.

- [X] T012 [US2] `GET/PATCH/DELETE /api/core/aparelhos` e `POST /api/core/aparelhos/revogar-outros` em `backend/Notas.Api/Endpoints/AparelhosEndpoints.cs` (validação de `core_aparelhos.Nome` conforme `data-model.md`)
- [X] T013 [US2] Testes em `backend/Notas.Api.Tests/AparelhosTests.cs`: lista com o atual, renomear, revogar encerra a sessão, revogar outros, isolamento entre contas, limite de 20
- [X] T014 [P] [US2] `frontend/src/app/core/aparelhos.service.ts`
- [X] T015 [US2] Seção "Aparelhos" em `frontend/src/app/features/configuracoes/configuracoes.page.ts` e `.html`

## Phase 5: User Story 3 - Apps Android usam a mesma credencial (P2)

**Goal**: o núcleo serve os apps; os instalados não quebram.

**Independent Test**: cliente HTTP com `tipo: app` aparece na lista como app; cliente sem `aparelho` recebe a resposta de hoje.

- [X] T016 [US3] Testes em `backend/Notas.Api.Tests/AparelhosTests.cs`: `tipo: app` com nome informado; resposta sem `aparelho` não tem campos novos
- [X] T017 [US3] Registrar o contrato para os apps na seção de login do `README.md` (link para `specs/043-aparelhos-confiaveis/contracts/api.md`)

## Phase 6: Polish

- [X] T018 [P] Atualizar `specs/README.md`, `README.md` (linha "Autenticação") e a lista de specs do `CLAUDE.md`
- [X] T019 Rodar o quickstart automático inteiro, inclusive `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, e conferir a tela no navegador

## Dependencies

- Phase 2 antes de tudo. US1 antes de US2 (a lista precisa de aparelhos) e de US3. T010 e T011 dependem de T006–T008. T015 depende de T012 e T014.
- Paralelo: T004 com T002/T003; T011 com T010; T014 com T012.

## Implementation Strategy

MVP = Phases 2 e 3 (o aparelho para de pedir senha). A Phase 4 vem junto na mesma entrega, porque credencial sem validade só vai ao ar com revogação. Os apps Android adotam depois, nos repositórios deles.
