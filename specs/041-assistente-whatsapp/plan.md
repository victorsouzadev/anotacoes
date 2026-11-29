# Implementation Plan: Assistente do hub no WhatsApp e avisos do servidor

**Branch**: na branch da sessão (`spec/041-assistente-whatsapp`) | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/041-assistente-whatsapp/spec.md`

## Summary

São duas peças, que só se falam por dois arquivos JSON em `data/db/`:

- **Vigia (US1)**: script Python 3 (só a biblioteca padrão) `scripts/vigia.py` no cron do host, a cada 5 minutos, como o `limpeza.sh` e o `tetos.sh`.
  - Confere o hub pela URL pública, os contêineres pelo `docker inspect`, o disco, a memória, o swap e os arquivos de
    estado do backup.
  - Guarda incidentes e avisos em `data/db/vigia.json`.
  - Manda o WhatsApp direto para a API da Meta, pelo `urllib`.
  - Não depende do hub, do Postgres nem de contêiner nenhum, e não ocupa memória entre uma conferência e outra.
- **Plug-in `whatsapp` (US2 e US3)**: repositório novo `hub-whatsapp`, criado do `hub-modelo`, em .NET 9 com o
  `Hub.Plugin.Sdk`.
  - Recebe o webhook da Meta em `/whatsapp/webhook`, confere a assinatura `X-Hub-Signature-256` e só trata o número do
    dono.
  - Responde com os MCPs de Finanças, Tarefas e Cérebro e com o `vigia.json`.
  - Para falar com os MCPs e com a IA em nome do dono, pede ao núcleo tokens curtos numa rota nova,
    `/api/core/whatsapp/sessao`. Essa rota só aceita o segredo de serviço do plug-in `whatsapp`, e o dono é fixo na
    configuração do núcleo.
  - A IA não chama ferramentas sozinha. Ela devolve um JSON de intenção, que o plug-in confere contra uma lista fechada,
    executa e manda de volta à IA para redigir a resposta.
  - Gravar exige "SIM" em até 10 minutos.
  - Os comandos `status`, `ajuda`, `detalhes` e `anota` funcionam sem IA.
- **Janela de 24 h**: o plug-in grava `data/db/whatsapp-janela.json` com a hora da última mensagem do dono. A vigia lê esse
  arquivo para escolher entre texto livre e o modelo aprovado. Sem o arquivo, ou com ele velho, usa o modelo.

## Technical Context

**Language/Version**:
- Python 3.12 do sistema na vigia, só a biblioteca padrão (`urllib`, `json`, `fcntl`). Conferido na VPS em 2026-11-28.
  Saiu de sh com `jq` porque a máquina de estados com horários fica legível e testável sem `jq` local.
- C# .NET 9 no plug-in.
- Tela `/whatsapp/` em HTML com `@grafite/ui`, como a do `hub-agente`, sem Angular próprio.
- C# .NET 9 nas mudanças do núcleo e do SDK.

**Primary Dependencies**:
- `Hub.Plugin.Sdk` 1.8.0, nova: `IaDoHub` ganha uma sobrecarga que recebe o token, em vez do `HttpContext`.
- `@grafite/ui`.
- Nenhum pacote novo: Graph API, MCP (JSON-RPC sobre HTTP), Anthropic e OpenRouter são chamados com `HttpClient`.

**Storage**:
- Plug-in: schema `whatsapp` no banco `hub`, com as tabelas `whatsapp_mensagens` e `whatsapp_confirmacoes` e
  `Maximum Pool Size=2`.
- Vigia: `data/db/vigia.json` (incidentes, avisos, fotografia da última conferência) e `data/db/whatsapp-janela.json`.

**Testing**:
- `scripts/tests/test_vigia.py` (`unittest`), com funções puras, envio falso e relógio fixo. Entra no job `scripts` da CI.
- xUnit no plug-in, também com `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`: assinatura, deduplicação, comandos sem IA,
  validação da intenção, confirmação e limpeza dos 30 dias.
- `Notas.Api.Tests` para a rota `/api/core/whatsapp/sessao`.
- Teste do SDK para a sobrecarga do `IaDoHub`.

**Target Platform**: VPS Linux. A vigia roda no cron do root e o plug-in em contêiner, subido pelo deployer.

**Project Type**: script de host, plug-in web (backend, tela e webhook) e mudanças pequenas no núcleo e no SDK.

**Performance Goals**:
- Aviso em até 10 minutos (duas conferências de 5 minutos, SC-001).
- 95% das respostas em até 30 s (SC-004).
- Webhook responde 200 em menos de 1 s; o processamento é assíncrono.

**Constraints**:
- O teto de memória do plug-in é o de sempre (`--memory 256m`), com meta de até 100 MB medidos.
- A vigia não fica residente e cada conferência leva no máximo 30 s (10 s de limite por chamada HTTP).
- Nada de segredo em argumento de processo: a vigia manda pelo `urllib`, com o token só no cabeçalho.
- O token da Meta só pode mandar mensagens (`whatsapp_business_messaging`). Por isso o estado do modelo é deduzido do
  erro de envio, sem consultar a Meta.

**Scale/Scope**: um dono, algumas dezenas de mensagens por dia e, num mês normal, menos de 30 avisos.

## Constitution Check

| Princípio | Situação |
|---|---|
| I. Um hub, um login, um banco | Atende. A conversa é um plug-in com login do núcleo e schema próprio. A vigia é um script de host, como o backup e a limpeza: não é ferramenta e não tem tela própria, porque o que ela produz aparece na tela do plug-in. |
| II. Dados do usuário são sagrados | Atende. O plug-in só fala em nome do dono fixado no núcleo; gravar exige "SIM", e apagar é recusado. O histórico de 30 dias é exigência da spec (FR-018). Os segredos ficam em `data/plugins/env/whatsapp.env` e nunca vão para log. |
| III. Local-first | Não se aplica: é um canal online. |
| IV. IA com fallback e custo explícito | Atende. Os comandos sem IA funcionam sempre (FR-013), a intenção da IA é conferida contra uma lista fechada antes de executar, e o custo da Meta está explícito (SC-007). |
| V. Lógica pura com testes | Atende. As regras da vigia (dois sinais seguidos, lembrete, teto de 20, agrupamento) são funções puras em Python, testadas. No plug-in, assinatura, comandos, intenção e confirmação são classes puras, com testes. |
| VI. Grafite | Atende: a tela usa `@grafite/ui`. |
| VII. pt-BR | Atende, inclusive nas mensagens do WhatsApp. |
| VIII. Simplicidade | Ponto de atenção: a rota nova do núcleo emite tokens em nome do dono (ver Complexity Tracking). |
| Restrições técnicas | Atende: .NET 9, Minimal APIs, schema próprio criado pelo `Esquema.Garantir`. A vigia é um script de host, como o `deploy.py` e os de backup. |

**Gate**: aprovado, com a justificativa do Complexity Tracking. Revi o gate depois do desenho e nada mudou.

## Project Structure

### Documentation (this feature)

```text
specs/041-assistente-whatsapp/
├── plan.md, research.md, data-model.md, quickstart.md
└── contracts/
    ├── vigia.md            # vigia.py: conferências, vigia.json, whatsapp-janela.json, envio
    ├── webhook-meta.md     # GET e POST /whatsapp/webhook
    ├── nucleo-whatsapp.md  # POST /api/core/whatsapp/sessao
    └── conversa.md         # comandos, intenção da IA, ferramentas permitidas, confirmação, API da tela
```

### Source Code

```text
# núcleo (este repositório)
scripts/vigia.py                                         # US1
scripts/tests/test_vigia.py
scripts/postgres-hub.sh                                  # papel e schema whatsapp
backend/Notas.Api/Endpoints/WhatsappNucleoEndpoints.cs   # /api/core/whatsapp/sessao
backend/Notas.Api.Tests/WhatsappNucleoTests.cs
pacotes/Hub.Plugin.Sdk/Ia.cs                             # sobrecarga ObterConfiguracao(token, usuario), 1.8.0
.env.example, DEPLOY.md, README.md                       # HUB_WHATSAPP_DONO, whatsapp.env, cron da vigia
plugins.lock                                             # linha do whatsapp, num PR separado, com o dono

# hub-whatsapp (repositório novo, do hub-modelo)
backend/Whatsapp.Api/
├── Program.cs
├── Webhook/          # Assinatura.cs (HMAC), WebhookEndpoints.cs, Fila.cs (Channel)
├── Conversa/         # Comandos.cs (sem IA), Intencao.cs (validação), Atendente.cs (laço), Confirmacoes.cs
├── Hub/              # SessaoDoNucleo.cs (tokens), ClienteMcp.cs, VigiaArquivo.cs, Janela.cs
├── Meta/             # EnvioMeta.cs (texto livre)
├── Ia/               # ClienteIa.cs (anthropic | openrouter, só texto)
└── Dados/            # WhatsappDb.cs, Limpeza30Dias.cs
backend/Whatsapp.Api.Tests/
src/Plugin/wwwroot/    # tela /whatsapp/: incidentes, avisos pendentes, estado da conta, últimas mensagens
plugin.json, Dockerfile, .github/workflows/ci.yml

# hub-tarefas (PR pequeno, só na entrega da US3)
ferramenta MCP tarefas_criar
```

**Structure Decision**:
- A vigia fica no núcleo, junto dos outros scripts de host, porque precisa sobreviver à queda do hub e de qualquer
  contêiner (FR-005).
- A conversa é um plug-in comum.
- A única ponte nova com o núcleo é a rota de sessão.
- O plug-in nunca lê o banco de outra ferramenta: fala com elas pelos MCPs, com tokens `aud=<ferramenta>` emitidos pelo
  núcleo.
- A Anotação não está na lista de audiências, então o plug-in não tem como chegar nela.

## Entregas

1. **Vigia** (US1, MVP): `vigia.py`, os testes, o cron e o modelo `aviso_servidor` aprovado. Entrega sozinha, sem o
   plug-in.
2. **Plug-in só leitura** (US2): rota de sessão no núcleo, SDK 1.8.0, `hub-whatsapp` com o webhook, os comandos, a IA, a
   tela e a linha no `plugins.lock`.
3. **Gravação com SIM** (US3): confirmações, `capture` no Cérebro e `tarefas_criar` no `hub-tarefas`.

## Complexity Tracking

| Violação | Por que é necessária | Alternativa mais simples, recusada porque |
|---|---|---|
| Rota do núcleo que emite tokens em nome do dono para um plug-in | A mensagem da Meta não traz login. Sem um token do dono, o plug-in não lê os MCPs nem a IA (`/api/core/ia` recusa o token de serviço). | Token MCP estático colado no `whatsapp.env`: não abre a IA e vale para todos os MCPs, Anotação inclusive. Chave de IA própria do plug-in: fere o Princípio IV (IA configurada por usuário). |
| Script de host fora do deployer (vigia) | Precisa avisar quando o hub, o Docker ou o Postgres caem (FR-005). | Um serviço dentro do hub cai junto com ele. Um contêiner à parte gasta memória o tempo todo e depende do Docker. |
