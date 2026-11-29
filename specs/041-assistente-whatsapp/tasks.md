# Tasks: Assistente do hub no WhatsApp e avisos do servidor

**Input**: os documentos em `specs/041-assistente-whatsapp/`: plan, research, data-model, contracts e quickstart.

**Organização**: as tarefas seguem as histórias da spec. Os testes entram porque a constituição (Princípio V) e a CI pedem.

**Onde fica cada código**:
- Os caminhos que começam com `hub-whatsapp/` são do repositório novo, criado do `hub-modelo`, que usa `src/Plugin/` e
  `tests/Plugin.Tests/`. Onde a tarefa diz `backend/Whatsapp.Api/`, leia `src/Plugin/`.
- Os outros caminhos são do núcleo.

## Phase 1: Setup

- [X] T001 [P] Configuração dos novos segredos:
  - em `.env.example`: `HUB_WHATSAPP_DONO` e um comentário apontando para `data/plugins/env/whatsapp.env`;
  - em `DEPLOY.md`: a lista das variáveis do `whatsapp.env` (research.md R5), sem nenhum valor.
- [X] T002 [P] Incluir `/var/log/notas-vigia.log` (e o `notas-tetos.log`, que faltava) em `scripts/logrotate-notas-limpeza`.

## Phase 2: Foundational

- [X] T003 Mudanças no SDK (`pacotes/Hub.Plugin.Sdk/Ia.cs`):
  - nova sobrecarga `IaDoHub.ObterConfiguracao(string token, string usuario, CancellationToken)`, que a versão com
    `HttpContext` passa a usar por dentro;
  - SDK na versão 1.8.0, em `pacotes/Hub.Plugin.Sdk/Hub.Plugin.Sdk.csproj`;
  - teste em `pacotes/Hub.Plugin.Sdk.Tests/`.

## Phase 3: User Story 1, avisos do servidor (P1) 🎯 MVP

**Goal**: com o hub ou um contêiner com problema por 15 minutos, chega um aviso, e depois um de volta.

**Independent Test**: os cenários da entrega 1 do quickstart.

- [X] T004 [US1] Testes em `scripts/tests/test_vigia.py` (`unittest`), com envio falso e relógio fixo. Casos:
  - problemas vistos (contêineres, disco, memória, backup, cópia externa);
  - oscilação, sem aviso;
  - começo e fim, com a duração;
  - nenhuma repetição;
  - lembrete de 24 h;
  - vários problemas numa mensagem;
  - teto de 20 e o resumo;
  - envio que falha fica pendente e sai depois;
  - `forma_de_envio`: texto ou modelo;
  - sem configuração;
  - o token nunca aparece no log.
  - Referência: os campos `Incidente.estado`, `Aviso.situacao` e `Aviso.tipo` do data-model.md.
- [X] T005 [US1] Implementar `scripts/vigia.py` pelo contracts/vigia.md: as funções puras, `principal`, `fcntl.flock`, a
  gravação atômica de `data/db/vigia.json` e o envio pelo `urllib`. Também `VIGIA_SEM_ENVIO=1` (o quickstart usa).
- [X] T006 [US1] Incluir `scripts/tests/test_vigia.py` no job `scripts` de `.github/workflows/ci.yml`.
- [X] T007 [US1] Na seção "Rotinas" do `DEPLOY.md`: a linha do cron da vigia, o teste com `VIGIA_SEM_ENVIO=1` e o modelo
  `aviso_servidor` (texto de research.md R4). No `README.md`, uma linha sobre a vigia na estrutura do projeto.
- [X] T008 [US1] Com o dono e com confirmação, na VPS (feito em 2026-11-28; a primeira conferência mostrou o swap cheio de
  páginas paradas, e a regra mudou no PR 132):
  - criar `data/plugins/env/whatsapp.env`;
  - mover `WHATSAPP_NUMERO_ID`, `WHATSAPP_DESTINO` e `WHATSAPP_MODELO`;
  - o dono cola o token;
  - rodar com `VIGIA_SEM_ENVIO=1`;
  - incluir a linha do cron.

## Phase 4: User Story 2, perguntar pelo WhatsApp (P2)

**Goal**: o dono pergunta e recebe a resposta com os dados do hub; outros números não recebem nada.

**Independent Test**: os cenários da entrega 2 do quickstart.

- [X] T009 [US2] Criar a rota `POST /api/core/whatsapp/sessao` (contracts/nucleo-whatsapp.md) em
  `backend/Notas.Api/Endpoints/WhatsappNucleoEndpoints.cs`:
  - lista fixa `AudienciasDoWhatsapp`;
  - `HUB_WHATSAPP_DONO`, lido da configuração `Whatsapp:Dono`;
  - limite de 30 pedidos por minuto;
  - registrar a rota em `Program.cs`.
- [X] T010 [US2] Testes em `backend/Notas.Api.Tests/WhatsappNucleoTests.cs`, com os cinco casos do contrato.
- [X] T011 [US2] Papel e schema `whatsapp` em `scripts/postgres-hub.sh`.
- [X] T012 [US2] Criar o repositório `hub-whatsapp` a partir do `hub-modelo`. Exige a confirmação do dono, porque grava no
  GitHub.
  - Em 2026-11-28 o código ficou pronto numa pasta local (`../hub-whatsapp`, com commit e 45 testes nos dois modos). Falta
    criar o repositório e enviar.
  - A CI dele baixa o SDK 1.8.0 da Release `sdk-v1.8.0`, que só sai depois do merge deste núcleo.
  - `plugin.json`: `id: whatsapp`, `rota: /whatsapp`, `tabelas.prefixo: whatsapp_`, `usaIa: true`, `mcp: null`.
- [X] T013 [P] [US2] Criar as entidades `whatsapp_mensagens` e `whatsapp_confirmacoes` em
  `hub-whatsapp/backend/Whatsapp.Api/Dados/WhatsappDb.cs`.
  - Usam os campos `Mensagem.meta_id` (único), `Mensagem.direcao`, `Mensagem.situacao` e `Mensagem.texto`, e o índice
    parcial de `Confirmacao` (data-model.md).
- [X] T014 [P] [US2] Criar a verificação HMAC e a do `verify_token`, em tempo constante, em
  `hub-whatsapp/backend/Whatsapp.Api/Webhook/Assinatura.cs`, com testes.
- [X] T015 [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Webhook/WebhookEndpoints.cs` e `Fila.cs`, pelo
  contracts/webhook-meta.md:
  - deduplicação por `meta_id`;
  - número do dono;
  - mascaramento;
  - `whatsapp-janela.json`;
  - `statuses`;
  - reprocessamento na subida;
  - limite de chamadas.
  - Testes de integração.
- [X] T016 [P] [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Conversa/Comandos.cs`, com `ajuda`, `status`, `detalhes` e
  testes. O `status` e o `detalhes` vêm de `Hub/VigiaArquivo.cs`.
- [X] T017 [P] [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Hub/SessaoDoNucleo.cs` (tokens em cache até 30 s antes do
  `exp`) e `ClienteMcp.cs` (`tools/list` e `tools/call`, catálogo de 1 h filtrado pela lista permitida).
- [X] T018 [P] [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Ia/ClienteIa.cs`, só texto, para `anthropic` e
  `openrouter`.
- [X] T019 [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Conversa/Intencao.cs` (validação pura, com testes) e
  `Atendente.cs` (laço do contracts/conversa.md, recusas, IA fora, limpeza de segredos).
- [X] T020 [P] [US2] Criar `hub-whatsapp/backend/Whatsapp.Api/Meta/EnvioMeta.cs` (texto livre) e
  `Dados/Limpeza30Dias.cs` (`BackgroundService`).
- [X] T021 [US2] Criar a tela `hub-whatsapp/src/Plugin/wwwroot/index.html` (HTML com `@grafite/ui`, como o `hub-agente`), rota `/whatsapp/`: painel e mensagens
  (contracts/conversa.md, API da tela).
- [X] T022 [US2] Linha `whatsapp:` no `plugins.lock`, num PR separado, com o dono. Depois, `HUB_WHATSAPP_DONO`, o webhook na
  Meta e o `whatsapp.env` completo (quickstart).

## Phase 5: User Story 3, gravar com SIM (P3)

**Goal**: "anota" e "cria a tarefa" gravam uma vez só, depois do SIM.

**Independent Test**: os cenários da entrega 3 do quickstart.

- [X] T023 [US3] Criar `hub-whatsapp/backend/Whatsapp.Api/Conversa/Confirmacoes.cs`:
  - abrir, usar com `UPDATE ... WHERE usada_em IS NULL AND expira_em > now()` e cancelar;
  - testes de SIM repetido, SIM atrasado e outra mensagem (`Confirmacao.usada_em`, `Confirmacao.expira_em` do
    data-model.md).
- [X] T024 [US3] Comando `anota` e `acao: gravar` no `Atendente` com `cerebro.capture`.
- [ ] T025 [US3] No repositório `hub-tarefas`, num PR próprio: a ferramenta MCP `tarefas_criar` (título e data opcional).
  Depois, incluir a ferramenta na lista de gravação do plug-in.

## Phase 6: Polish

- [X] T026 Varredura de segredos do quickstart (SC-008) e medida de memória (FR-021).
  - 2026-11-28: 85 MB de 256 MB no ar.
  - O log de requisições do ASP.NET gravava a URL do webhook com o `hub.verify_token`. Corrigido no hub-whatsapp#1 (só
    Warning do framework), no ar em `b918549`. O dono decidiu manter o token.
  - 2026-11-28, com a conversa real (status, ajuda, resumo do mês, overview do cérebro): nenhum token da Meta,
    Bearer, chave `sk-`, token do GitHub, JWT, `Password=` nem token de verificação no banco nem no log do plug-in.
  - Correções que a conversa real pediu: dono sem o nono dígito (hub-whatsapp#2 e #3), erro do `failed` registrado,
    avisos da vigia ao `waId` e markdown da IA no formato do WhatsApp.
- [X] T027 Status da 041 em `specs/README.md` e as tarefas marcadas aqui.

## Dependencies

- A US1 (T004 a T008) não depende do plug-in: é o MVP e pode ir para a VPS sozinha.
- A US2 depende de T003, T009, T011 e T012.
- A US3 depende da US2 e, para tarefas, do T025.
- [P] = arquivos diferentes, sem dependência entre si dentro da fase.

## Implementation Strategy

1. Entrega 1: T001, T002, T004 a T007 no núcleo, num PR; depois o T008 na VPS.
2. Entrega 2: T003, T009 a T011 no núcleo; T012 a T021 no `hub-whatsapp`; o T022 com o dono.
3. Entrega 3: T023 a T025.
