# Implementation Plan: Melhorias do assistente no WhatsApp, terceira rodada

**Branch**: na branch da sessão (`specs/045-melhorias-chatbot-3`) | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/045-melhorias-chatbot-3/spec.md`

## Summary

O trabalho fica em dois plug-ins, um PR por repositório. O núcleo muda só na documentação e no `plugins.lock`.

- **hub-tarefas**: duas leituras novas, `tarefas_agenda(de, ate)` e `tarefas_obter(id)` (R1).
- **hub-whatsapp**:
  - **Agenda (US1)**: `tarefas.tarefas_agenda` e `tarefas.tarefas_obter` entram nas leituras permitidas, e o texto de
    instruções manda usar a agenda para perguntas sobre um dia ou um período.
  - **Falhas (US2)**:
    - o laço repete uma vez a rodada em que a IA não respondeu (R2);
    - a falha conta em `whatsapp_uso_ia.Falhas`;
    - `Executar` traduz o resultado de erro e repete uma vez o erro técnico (R3).
  - **Áudio (US3)**:
    - a transcrição vai com `reasoning.effort=low`/`exclude` e com o modelo de `WHATSAPP_IA_MODELO_AUDIO`, se houver (R4);
    - o tempo dela vai para `whatsapp_mensagens.TranscricaoMs`.
  - **Vários pedidos (US4)**: o laço devolve até 3 gravações da mesma rodada. Uma só segue como hoje; duas ou três viram
    a confirmação `lote` (R5).
  - **Adiar (US5)**: o lembrete sozinho leva `feito:`, `adiar:<aviso>:1h` e `adiar:<aviso>:amanha`. O botão monta
    `tarefas_editar` a partir do `PrevistoPara` do aviso (R6).
  - **Lista de tarefas (US6)**:
    - a ferramenta local `whatsapp.tarefas_para_agir` vira uma lista com ids `tarefa:<id>`;
    - o `list_reply` desse prefixo chama `tarefas_obter` e responde com os botões `tarefa:<id>:concluir`,
      `tarefa:<id>:amanha` e `tarefa:<id>:semana`;
    - cada botão abre a confirmação de `tarefas_editar` (R7).

## Technical Context

**Language/Version**: C# / .NET 9 (os dois plug-ins)
**Primary Dependencies**: Hub.Plugin.Sdk 2.0.0, ModelContextProtocol (hub-tarefas), EF Core + Npgsql
**Storage**: banco compartilhado do hub. `Esquema.Garantir` do SDK cria as colunas novas
(`whatsapp_uso_ia.Falhas`, `whatsapp_mensagens.TranscricaoMs`) com padrão, sem migração.
**Testing**: xUnit nos dois plug-ins, com Postgres de teste (`HUB_PG_TESTE`), também em modo invariante
**Target Platform**: contêineres na VPS de 1,9 GiB
**Project Type**: plug-ins web (API + MCP)
**Performance Goals**: a agenda de um dia é respondida com 1 consulta; o áudio não fica mais lento que hoje
**Constraints**:
- nada grava sem confirmação;
- os botões da Meta têm até 20 caracteres no título e 256 no id, e vão no máximo 3 por mensagem;
- a lista tem até 10 linhas, com título de até 24 caracteres;
- a repetição da IA conta no teto diário.

**Scale/Scope**: um dono, poucas dezenas de mensagens por dia

## Constitution Check

| Princípio | Como a 045 cumpre |
|---|---|
| I. Ferramentas pequenas e independentes | Cada plug-in muda no próprio repositório. O núcleo só troca o `plugins.lock`. |
| II. Dados do dono | Nada sai do hub. O erro técnico fica no log e no resultado da confirmação. |
| III. Segurança | As leituras novas filtram pelo usuário. Os botões novos abrem a confirmação, e o título vem do Tarefas, não da IA. |
| IV. A resposta da IA é conferida | As gravações em lote passam uma a uma pela lista fechada e pelo esquema; o resumo é montado pelo plug-in. |
| V. Simples | Sem tabela nova: o lote usa as colunas da confirmação, e as medidas ganham duas colunas. |
| VI. Testes | Testes de unidade e de integração para cada FR, com os textos reais da VPS. |
| VII. pt-BR | Mensagens, botões e documentação em pt-BR, com datas no horário de Brasília. |

Nenhuma violação.

## Project Structure

### Documentation (this feature)

```text
specs/045-melhorias-chatbot-3/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── ferramentas.md      # tarefas_agenda, tarefas_obter, whatsapp.tarefas_para_agir
│   └── whatsapp-meta.md    # ids dos botões e da lista
└── tasks.md
```

### Source Code (repository root)

```text
hub-tarefas/src/Plugin/Mcp/TarefasMcpTools.cs     # Agenda e Obter
hub-tarefas/tests/Plugin.Tests/                    # testes das leituras
hub-whatsapp/src/Plugin/Hub/Ferramentas.cs         # permitidas e a ferramenta local
hub-whatsapp/src/Plugin/Conversa/Laco.cs           # repetição e lote
hub-whatsapp/src/Plugin/Conversa/Conversa.cs       # erros, lote, botões novos
hub-whatsapp/src/Plugin/Ia/ClienteIa.cs            # transcrição
hub-whatsapp/src/Plugin/Avisos/Avisos.cs           # botões do lembrete
hub-whatsapp/src/Plugin/Dados/Banco.cs             # colunas novas
hub-whatsapp/src/Plugin/ (medidas)                 # falhas e transcrição na tela
hub-whatsapp/tests/Plugin.Tests/Spec045Tests.cs
```

**Structure Decision**: um PR no hub-tarefas, um no hub-whatsapp e um no núcleo (documentação e `plugins.lock`, depois
dos dois merges).

## Complexity Tracking

Nenhuma.
