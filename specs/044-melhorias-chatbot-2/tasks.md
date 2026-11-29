# Tasks: Melhorias do assistente no WhatsApp, segunda rodada

**Input**: os documentos em `specs/044-melhorias-chatbot-2/`: plan, research, data-model, contracts e quickstart.

**Organização**: por repositório na fase 2 (as ferramentas que o WhatsApp vai usar) e por história depois. Os testes entram
porque a constituição (princípio V) e a CI pedem. "[dono]" marca o que depende do dono.

## Phase 1: Setup

- [x] T001 Declarar `WHATSAPP_MODELO_AVISO`, `WHATSAPP_IA_PRECO_MILHAO` e `WHATSAPP_DOLAR` em `hub-whatsapp/src/Plugin/Configuracao.cs` e no README do plug-in, sem valor.

## Phase 2: Foundational (as ferramentas dos outros plug-ins)

- [x] T002 [P] hub-tarefas: coluna `LembreteMinuto` em `src/Plugin/Data/TasksModels.cs` (data-model.md `tasks_items.LembreteMinuto`), `hora` em `tarefas_criar` e `tarefas_editar`, leituras `tarefas_lembretes` e `tarefas_do_dia` em `src/Plugin/Mcp/TarefasMcpTools.cs` (contracts/ferramentas.md). Testes em `tests/Plugin.Tests/PluginTests.cs`: hora sem data recusada, lembrete devido e não devido, concluída fora, o `PUT` de sincronização não apaga o campo.
- [x] T003 [P] hub-financas: `financas_lancar`, `financas_desfazer_lancamento`, `financas_ultimo_lancamento_bot` e `financas_orcamento_mes` em `src/Plugin/Mcp/FinancasMcpTools.cs`, com o serviço em `src/Plugin/Services/Financas/LancamentoDoBot.cs` (data-model.md, lançamento do bot). Testes: o mesmo `operacao` não duplica, o desfazer recusa depois de 10 min, de outro usuário e de outra origem; orçado e gasto por categoria.
- [x] T004 [P] hub-cerebro: `capture_file` em `src/Hub/Mcp/VaultTools.cs` pelo mesmo serviço do `POST /captures/file`, até 10 MB, só imagem e PDF. Teste em `tests/Hub.Tests/`.

## Phase 3: User Story 1 e 2 - Lembretes e avisos (P1) 🎯 MVP

**Goal**: avisos que chegam sozinhos. **Independent Test**: quickstart, cenários 1 a 5 e 14.

- [x] T005 [US1] Tabela `whatsapp_avisos` e preferência `avisos` em `hub-whatsapp/src/Plugin/Dados/Banco.cs` (data-model.md `whatsapp_avisos.*`).
- [x] T006 [US1] Regras puras em `hub-whatsapp/src/Plugin/Avisos/Regras.cs`: silêncio, decisão de envio (janela, modelo, resumo, atraso de 12 h), agrupamento e chaves (research R2 e R3). Testes em `tests/Plugin.Tests/AvisosTests.cs`.
- [x] T007 [US1] Serviço de fundo `hub-whatsapp/src/Plugin/Avisos/Avisos.cs`: gera os lembretes (`tarefas_lembretes`), as tarefas do dia (18h, `tarefas_do_dia`), o orçamento (`financas_orcamento_mes`, a cada 30 min) e o teto; envia; entrega os pendentes na próxima mensagem do dono pelo `Processador`; põe os adiados no resumo da manhã.
- [x] T008 [US1] Envio do modelo `aviso_hub` e dos botões *Feito* em `hub-whatsapp/src/Plugin/Meta/Meta.cs`; o toque em `feito:<tarefa>` abre a confirmação de concluir em `Conversa/Conversa.cs`.
- [x] T009 [US1] `hora` no resumo de `tarefas_criar` e `tarefas_editar` (`ResumoDaGravacao`), a instrução da IA para lembretes, os comandos `avisos liga`, `avisos desliga` e `avisos`, e a ajuda.

## Phase 4: User Story 3 - Gastos (P2)

- [x] T010 [US3] Imagem e documento no webhook (`Webhook/Webhook.cs`) e na IA (`Ia/ClienteIa.cs`: imagem e PDF como entrada), contando no teto (research R5).
- [x] T011 [US3] `financas` sai de "só leitura" em `Hub/Ferramentas.cs`: entram as ferramentas `ReadOnly` e as duas de gravação; resumos de `financas_lancar` e `financas_desfazer_lancamento`; checagem de repetido pelo `financas_ultimo_lancamento_bot` antes de abrir a confirmação; `operacao` preenchido com o id da confirmação.
- [x] T012 [US3] Testes em `tests/Plugin.Tests/GastosTests.cs`: foto vira confirmação com o valor, nada grava sem *Gravar*, o desfazer pede confirmação, imagem conta no teto.

## Phase 5: User Story 4 - Conversa (P2)

- [x] T013 [US4] Citação: `context.id` no webhook vira `Mensagem.Citada`, e o texto citado entra no histórico (research R7).
- [x] T014 [US4] `whatsapp.escolher` (ferramenta local) manda a lista interativa; o `list_reply` volta como mensagem do dono.
- [x] T015 [US4] Mover captura (`cerebro.process_inbox_item`) e foto ou PDF para o Cérebro (`cerebro.capture_file`, a mídia baixada de novo no *Gravar*).
- [x] T016 [US4] Testes: citação no histórico, lista com 2 a 10 opções, captura de PDF com a mídia baixada só depois do *Gravar*.

## Phase 6: User Story 5 - Cuidar do bot (P3)

- [x] T017 [US5] Colunas `Citada`, `RespondeA`, `DuracaoMs`, `ForaDaJanela`, `ErroCodigo` em `whatsapp_mensagens`, e `Tokens` e `CustoUsd` em `whatsapp_uso_ia` (data-model.md); o custo vem do provedor ou de tokens × preço (research R8).
- [x] T018 [US5] `GET /whatsapp/api/medidas` (média, p95, uso, custo, erros, janela), na tela `wwwroot/index.html`, com testes do percentil e do custo.
- [x] T019 [US5] Aviso do teto a 80% (chave `teto:<dia>`) pelo serviço de avisos.
- [x] T020 [US5] Teste diário no plug-in: id `teste-e2e-` responde `pong` sem IA nem Meta e grava `/data/db/whatsapp-teste.json` (contracts/teste-diario.md). Teste de ponta a ponta pelo webhook assinado.
- [x] T021 [US5] Núcleo: o teste diário na vigia (`scripts/vigia.py`), com o incidente `whatsapp:teste`, e testes em `scripts/tests/test_vigia.py`.

## Phase 7: Polish

- [x] T022 README e `DEPLOY.md` (modelo `aviso_hub`, variáveis novas, teste diário), `specs/README.md` e as versões no `plugins.lock` do núcleo.
- [ ] T023 [dono] Aprovar o modelo `aviso_hub` na Meta e pôr a forma de pagamento; rodar o quickstart no celular.

## Dependencies & Execution Order

- T002–T004 vêm antes das fases 3 a 6, que usam essas ferramentas. Eles podem correr juntos, um repositório cada.
- Fases 3 a 6 ficam no hub-whatsapp, em sequência (os mesmos arquivos), num PR só.
- T021 e T022 fecham no núcleo, depois de os plug-ins terem imagem publicada.

## Notas da implementação (2026-11-29)

- As regras puras (T006) ficaram em `Avisos/Avisos.cs`, na classe `RegrasDosAvisos`, junto do serviço.
- Os testes de T006, T012, T016, T018 e T020 ficaram num arquivo só, `hub-whatsapp/tests/Plugin.Tests/Spec044Tests.cs`.
- O botão *Feito* leva o id do aviso (`feito:<aviso>`); o aviso guarda a tarefa.
- T022: as versões no `plugins.lock` são as dos merges: tarefas `9d6165a`, financas `96a0496`, cerebro `077b427` e whatsapp `f574172`.
