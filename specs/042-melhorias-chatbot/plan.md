# Implementation Plan: Melhorias do assistente do hub no WhatsApp

**Branch**: na branch da sessão (`specs/042-melhorias-chatbot`) | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/042-melhorias-chatbot/spec.md`

## Summary

Quase tudo acontece no plug-in `hub-whatsapp`, a mesma peça da 041. Só a criação de tarefas exige mudar outro
repositório, o `hub-tarefas`.

- **Pacote 1 (US1)**:
  - **Lida e "digitando…"**: logo que a mensagem do dono entra na fila, o plug-in chama o endpoint de mensagens da
    Cloud API com `status: read` e `typing_indicator` (R1).
  - **Botões**: a confirmação sai como mensagem `interactive` com dois botões. O webhook passa a ler `button_reply` e
    a tratá-lo como o SIM da 041 (R2).
  - **Envio**: o `EnvioMetaHttp` tenta de novo, só em falha temporária (R3).
  - **Histórico**: só entra no histórico a resposta aceita pela Meta (R4).
- **Pacote 2 (US2)**:
  - **Laço de ferramentas**: o `Atendente` troca o JSON próprio pelo "tool calling" nativo do provedor de IA do hub. São
    até 3 rodadas, e as ferramentas vêm da mesma lista fechada (R5).
  - **Gravação**: uma ferramenta de gravação nunca executa; vira confirmação com botões.
  - **Resposta direta**: sem ferramenta, a IA responde numa chamada só (R6).
  - **Teto diário**: cada chamada à IA passa por um contador diário no banco do plug-in (R7).
  - **Volta para o fluxo antigo**: se o provedor ou o modelo recusar ferramentas, vale o fluxo JSON da 041.
- **Pacote 3 (US3)**:
  - **Voz**: o áudio é baixado da Graph API, enviado ao mesmo provedor de IA como entrada de áudio, transcrito e
    descartado. Depois segue como texto (R8).
  - **Tarefas**: `tarefas_criar` é ferramenta nova do MCP do `hub-tarefas`, num PR próprio. O plug-in já a tem na lista
    de gravação (R9).
  - **Resumo da manhã**: um `BackgroundService` envia às 7h (horário de Brasília), se estiver ligado e a janela de 24 h
    estiver aberta (R10).

## Technical Context

**Language/Version**: C# 12, .NET 9 (plug-in `hub-whatsapp` e `hub-tarefas`).

**Primary Dependencies**:
- Só o que os plug-ins já usam: `Hub.Plugin.Sdk` 1.8.0, ASP.NET Core Minimal APIs, EF Core e Npgsql.
- Nenhum pacote novo. As chamadas à Meta e à OpenRouter já são `HttpClient` puro.

**Storage**:
- Schema `whatsapp` no banco `hub`, criado pelo `Esquema.Garantir`. Ele cria as tabelas novas e acrescenta colunas que
  faltam, então não há migração.
- Tabelas novas: `whatsapp_uso_ia` e `whatsapp_preferencias`.
- Colunas novas em `whatsapp_confirmacoes`: `com_botoes` e `wamid_pedido`.
- O `hub-tarefas` grava no schema `tarefas` dele.

**Testing**:
- xUnit com os fakes que já existem (`EnvioFalso`, `IaFalsa`, `FerramentasFalsas`).
- Fakes novos: Meta com falha temporária e IA com chamadas de ferramenta.
- Suíte inteira também com `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.

**Target Platform**: contêiner do plug-in na VPS, subido pelo deployer pela versão fixada no `plugins.lock`.

**Project Type**: plug-in web (backend e webhook), mais uma ferramenta MCP nova no `hub-tarefas`.

**Performance Goals**:
- "Lida" e "digitando…" em até 2 s (SC-001).
- Pergunta simples respondida em até 4 s (SC-005).

**Constraints**:
- Teto de 256 MB do contêiner, sem modelo local.
- O áudio fica só na memória, até 2 MB, e é descartado depois da transcrição.
- Segredos nunca vão ao log nem à IA.
- Só o número do dono. Anotação fora.

**Scale/Scope**: um dono, algumas dezenas de mensagens por dia, no máximo um resumo por dia.

**Fatos conferidos em 2026-11-28**:
- A IA do hub é `openrouter` com `google/gemini-3.6-flash` (`nucleo.configuracoes_ia`).
- Esse modelo aceita entrada de áudio e chamada de ferramentas pela OpenRouter.

## Constitution Check

| Princípio | Como a 042 cumpre |
|---|---|
| I. Um hub, um login, um banco | Tudo no plug-in `whatsapp` e no `hub-tarefas`, cada um no próprio schema. O login segue o do núcleo (sessão do dono da 041). Nenhum serviço novo. |
| II. Dados sagrados | Só colunas e tabelas novas, sem apagar nada. O áudio não é guardado, e a transcrição passa pela limpeza de segredos. O token da Meta segue só no `.env`. |
| III. Local-first | Não se aplica: canal online por natureza. |
| IV. IA com fallback e custo explícito | Comandos sem IA (`status`, `detalhes`, `anota`, `ajuda`, `resumo`) seguem funcionando. O teto diário torna o custo explícito, e o provedor é o configurado em `/configuracoes`. Gravação só com botão ou SIM, e toda chamada de ferramenta é conferida contra a lista fechada e o esquema. O fluxo JSON da 041 fica como volta. |
| V. Lógica pura com testes | Conversão de botões, regras de nova tentativa, montagem das ferramentas para a IA, laço de rodadas, contador e regra do resumo ficam em classes sem ASP.NET, com testes. Cada bug real da 041 tem teste. |
| VI. Grafite | A tela do plug-in só ganha linhas (uso de IA, resumo), com os mesmos componentes. |
| VII. pt-BR | Mensagens, botões ("Gravar", "Cancelar") e documentação em pt-BR. Datas e horas no horário de Brasília, sem depender da cultura. |
| VIII. Simplicidade | Nenhuma dependência nova. O laço substitui as duas chamadas fixas da 041 e não acrescenta camada. O resumo é um `BackgroundService` no mesmo processo, sem fila nem cron novo. |

**Gate**: aprovado sem exceções. Revi depois do desenho e nada mudou.

## Project Structure

### Documentation (this feature)

```text
specs/042-melhorias-chatbot/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── whatsapp-meta.md     # leitura, digitando, botões, mídia, nova tentativa
│   ├── ia-ferramentas.md    # laço de tool calling, áudio, teto
│   ├── conversa.md          # comandos novos e mudanças na ordem de tratamento
│   └── tarefas-criar.md     # ferramenta MCP nova no hub-tarefas
├── checklists/requirements.md
└── tasks.md
```

### Source Code

```text
hub-whatsapp/
├── src/Plugin/
│   ├── Meta/Meta.cs            # EnvioMeta: Lida, Botoes, Midia, nova tentativa; Processador; Resumo (BackgroundService)
│   ├── Webhook/Webhook.cs      # Evento lê interactive.button_reply e audio.id
│   ├── Conversa/Conversa.cs    # Atendente com laço de ferramentas; Comandos "resumo"
│   ├── Conversa/Laco.cs        # novo: rodadas, conversão catálogo → ferramentas da IA, conferência
│   ├── Ia/ClienteIa.cs         # Completar com ferramentas (OpenRouter e Anthropic) e Transcrever (áudio)
│   ├── Ia/Teto.cs              # novo: contador diário em whatsapp_uso_ia
│   └── Dados/Banco.cs          # UsoIa, Preferencia, colunas novas em Confirmacao
└── tests/Plugin.Tests/         # testes por item do pacote

hub-tarefas/                    # PR próprio
└── (MCP) tarefas_criar         # titulo obrigatório, data opcional (yyyy-MM-dd)

notas-vps/
├── plugins.lock                # versões novas de whatsapp e tarefas
└── specs/042-melhorias-chatbot/
```

**Structure Decision**: o mesmo desenho da 041. O plug-in concentra a conversa, o `hub-tarefas` ganha só a
ferramenta, e o núcleo não muda.

## Entregas

1. **Pacote 1 (US1, MVP)**: lida e digitando, botões, nova tentativa e histórico. Sai sozinho, numa versão do plug-in.
2. **Pacote 2 (US2)**: laço de ferramentas, resposta direta e teto. Depende dos botões (gravação no laço vira
   confirmação com botões).
3. **Pacote 3 (US3)**: voz, `tarefas_criar` (PR no `hub-tarefas` e versão no `plugins.lock`) e resumo da manhã.

Cada entrega é um PR no `hub-whatsapp` e uma linha nova no `plugins.lock`.

## Complexity Tracking

Nenhuma violação a justificar.
