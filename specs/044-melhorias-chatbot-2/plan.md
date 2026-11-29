# Implementation Plan: Melhorias do assistente no WhatsApp, segunda rodada

**Branch**: na branch da sessão (`specs/044-melhorias-chatbot-2`) | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/044-melhorias-chatbot-2/spec.md`

## Summary

O trabalho fica nos plug-ins, um PR por repositório. O núcleo só muda na vigia, para o teste diário, e no `plugins.lock`.

- **hub-tarefas**:
  - horário de lembrete opcional na tarefa (`LembreteMinuto`, minutos depois da meia-noite em Brasília). A data vem do
    vencimento, então o lembrete segue a tarefa quando a data muda pela tela (R1);
  - `tarefas_criar` e `tarefas_editar` ganham `hora`;
  - duas leituras novas: `tarefas_lembretes` (os que já deviam ter saído e seguem abertos) e `tarefas_do_dia`.
- **hub-financas**:
  - três ferramentas novas: `financas_lancar` (gravação: lançamento manual marcado `whatsapp`),
    `financas_desfazer_lancamento` (gravação: só o mais recente do WhatsApp, até 10 min) e `financas_orcamento_mes`
    (leitura: orçado e gasto por categoria) (R4);
  - as duas de gravação saem da regra "Finanças é só leitura" do WhatsApp e entram na lista de gravação.
- **hub-cerebro**:
  - `capture_file`, ferramenta de gravação nova: recebe o arquivo em base64 e segue o mesmo caminho do
    `/captures/file`, que já guarda o arquivo e tira o texto de imagem e PDF (R6).
- **hub-whatsapp**:
  - **Avisos (US1 e US2)**: tabela `whatsapp_avisos` com chave única (nada sai duas vezes) e um serviço de fundo por
    minuto. Ele gera os avisos de lembrete, das tarefas do dia (18h), de orçamento e do teto de IA, aplica o silêncio
    22h–7h e envia: texto na janela, o modelo `aviso_hub` fora dela, ou espera a próxima mensagem do dono (R2, R3).
  - **Gastos (US3)**: foto, PDF, texto ou áudio vão à IA (imagem como entrada multimodal). A IA chama `financas_lancar`,
    que vira confirmação com resumo montado pelo plug-in, com checagem de repetido. "Desfaz o último" chama a ferramenta
    de desfazer, também com confirmação (R4, R5).
  - **Conversa (US4)**:
    - o `context.id` da citação entra no histórico;
    - a ferramenta local `whatsapp.escolher` manda uma lista interativa, e o `list_reply` volta como mensagem do dono;
    - concluir tarefa usa o `tarefas_editar` já existente;
    - mover captura usa o `cerebro.process_inbox_item`;
    - foto ou PDF sem gasto viram `cerebro.capture_file`, com a mídia baixada de novo na hora de gravar (R6, R7).
  - **Cuidar do bot (US5)**:
    - colunas novas na mensagem enviada: a que ela responde, a duração, fora da janela e o código do erro;
    - custo por chamada de IA no uso diário;
    - a tela mostra média e p95, custo, erros e janela;
    - o teste diário é uma mensagem assinada com id `teste-e2e-…`, que passa pelo webhook inteiro e responde só para
      `/data/db/whatsapp-teste.json`. A vigia lê esse arquivo e abre o incidente (R8, R9).

## Technical Context

**Language/Version**:
- C# / .NET 9 nos plug-ins whatsapp, tarefas e financas, com o SDK 2.0.0;
- .NET 10 no hub-cerebro;
- Python 3 só da biblioteca padrão na vigia.

**Primary Dependencies**:
- ASP.NET Core Minimal APIs;
- EF Core com Npgsql e `Esquema.Garantir`;
- ModelContextProtocol.AspNetCore nos MCPs;
- Cloud API da Meta (Graph v23);
- OpenRouter ou Anthropic pelo `IaDoHub`.

**Storage**:
- Postgres `hub`, um schema por plug-in;
- `/data/db` para os arquivos que a vigia lê;
- o arquivo da captura no vault do Cérebro.

**Testing**: xUnit com `BancoDeTeste` (Postgres real), normal e invariante; `unittest` para a vigia.

**Target Platform**: containers Linux na VPS de 1,9 GiB, atrás do Caddy.

**Project Type**: plug-ins web do hub (núcleo + plug-ins, specs 029–035).

**Performance Goals**:
- confirmação em até 15 s, ou 25 s com foto (SC-002);
- lembrete em até 1 min da hora (SC-001).

**Constraints**:
- `whatsapp` abaixo de 256 MB;
- a mídia não fica guardada no plug-in, e é baixada de novo na hora de gravar;
- nada grava sem os botões;
- dentro da janela, só texto livre.

**Scale/Scope**: um usuário, dezenas de mensagens por dia, até cerca de 20 avisos por dia.

## Constitution Check

| Princípio | Como a 044 cumpre |
|---|---|
| I. Um hub, um login, um banco | Cada plug-in só grava no próprio schema; o WhatsApp chega às outras ferramentas pelos MCPs, com o token do dono |
| II. Dados do usuário são sagrados | Toda gravação passa pelos botões. O desfazer só alcança o que o bot criou há até 10 min. O arquivo vai para o vault, com histórico |
| III. Local-first | Não muda: Tarefas e Finanças continuam a fonte; o lembrete é campo da tarefa |
| IV. IA com fallback e custo explícito | Teto diário, aviso a 80% e custo na tela; sem IA, os comandos e o envio dos avisos continuam |
| V. Lógica pura com testes | Regras puras: silêncio, agenda dos avisos, chave de repetição, percentil, leitura de horário, resumo do lançamento |
| VI. Grafite | A tela do WhatsApp segue o `@grafite/ui` |
| VII. pt-BR | Tudo em português, inclusive os modelos da Meta |
| VIII. Simplicidade | Sem fila externa nem cron novo: o serviço de fundo por minuto, que já existe para o resumo, ganha os avisos |

Sem violação. A revisão depois do desenho também passa: nenhuma tabela fora do prefixo de cada plug-in, e nenhuma
escrita sem confirmação.

## Project Structure

### Documentation (this feature)

```text
specs/044-melhorias-chatbot-2/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── ferramentas.md      # MCP novos: tarefas, financas, cerebro, e a lista de gravação do WhatsApp
│   ├── whatsapp-meta.md    # lista interativa, citação, imagem e documento, modelo aviso_hub
│   └── teste-diario.md     # mensagem de teste, arquivo de resultado e incidente da vigia
└── tasks.md
```

### Source Code (repository root)

```text
hub-tarefas/src/Plugin/   Data/TasksModels.cs (LembreteMinuto), Mcp/TarefasMcpTools.cs
hub-financas/src/Plugin/  Mcp/FinancasMcpTools.cs, Services/Financas/LancamentoDoBot.cs
hub-cerebro/src/Hub/      Mcp/VaultTools.cs (capture_file)
hub-whatsapp/src/Plugin/  Avisos/ (regras, serviço, envio), Conversa/ (citação, escolher, mídia),
                          Meta/ (lista, modelo, imagem/documento), Medidas/ (painel), Webhook/ (teste diário)
notas-vps/scripts/        vigia.py (incidente do teste diário), tests/test_vigia.py
```

**Structure Decision**: um PR por repositório, na ordem tarefas → financas → cerebro → whatsapp → núcleo (vigia, docs e
`plugins.lock`). O WhatsApp só passa a usar uma ferramenta nova quando ela existe no catálogo do MCP: sem ela, o
pedido cai na resposta "não consigo por aqui".

## Complexity Tracking

Sem violação a justificar.
