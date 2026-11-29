# Contrato: a conversa (plug-in `whatsapp`)

## Ordem de tratamento de uma mensagem do dono

1. Se não é texto, a resposta é: "Por enquanto eu só entendo texto."
2. Se há uma confirmação aberta:
   - `SIM` (também "sim", "s" ou "sim.", sem diferença de maiúscula e acento) executa e responde o resultado;
   - qualquer outra coisa cancela a confirmação, responde "Cancelei: <resumo>." e continua no passo 3 com a mensagem.
3. Comando sem IA (abaixo): responde.
4. Com a IA configurada, segue o laço de intenção. Sem a IA, responde: "A IA está fora (sem configuração ou sem
   resposta). Comandos que funcionam: status, detalhes, anota <texto>, ajuda."

## Comandos sem IA (FR-013)

São reconhecidos pela primeira palavra, sem diferença de maiúscula e acento.

| Comando | Resposta |
|---|---|
| `ajuda` | Lista de comandos e exemplos de perguntas |
| `status` | `fotografia` do `vigia.json`, com os incidentes abertos e a idade da conferência. Se a conferência tem mais de 15 min: "a vigia não confere desde HH:MM". |
| `detalhes` | Incidentes abertos ou fechados nas últimas 24 h, com o `historico` de cada um |
| `anota <texto>` ou `anota: <texto>` | Abre uma confirmação para `cerebro.capture` com o texto |

## Laço de intenção (com IA)

1. **Intenção**: o prompt leva o sistema (só ferramentas do hub, pt-BR, recusar o resto), as últimas 10 mensagens, o
   catálogo e a mensagem. A IA devolve JSON puro:

```json
{ "acao": "ler", "chamadas": [ { "ferramenta": "financas.financas_resumo_mes", "argumentos": { "mes": "2026-11" } } ] }
{ "acao": "gravar", "ferramenta": "cerebro.capture", "argumentos": { "text": "..." }, "resumo": "Nota na Inbox: ..." }
{ "acao": "recusar", "motivo": "fora_do_hub | proibida" }
{ "acao": "responder", "texto": "..." }
```

2. **Validação** (`Intencao.Validar`, função pura):
   - a ferramenta precisa estar na lista abaixo e os argumentos batem com o `inputSchema` do `tools/list`;
   - são até 3 chamadas;
   - `gravar` só aceita ferramenta de gravação;
   - a validação errada dá uma segunda tentativa com o erro; se falhar de novo, a resposta é "Não entendi. Tente
     *ajuda*."
3. **Execução**: as chamadas de leitura rodam em sequência, com 10 s cada. `gravar` só abre a confirmação: "Vou gravar
   <resumo>. Responda SIM em até 10 minutos."
4. **Resposta**: a IA recebe os resultados (até 8 KB por chamada) e escreve até 1.500 caracteres, em formato de WhatsApp
   (`*negrito*` e listas com `•`).
5. **Recusas** (FR-015 e FR-016):
   - `proibida`: "Isso só se faz pelo hub: <URL do hub>.";
   - `fora_do_hub`: "Eu só trato das ferramentas do hub: servidor, tarefas, finanças e Segundo Cérebro."

## Ferramentas permitidas

**Leitura**:
- `servidor.estado`: local, lê o `vigia.json`.
- `financas.*`: todas, porque o MCP de Finanças só lê.
- `tarefas.tarefas_listar` e `tarefas.tarefas_resumo`.
- `cerebro.search`, `cerebro.read_note`, `cerebro.list_notes`, `cerebro.list_inbox` e `cerebro.get_daily`.

**Gravação** (sempre com SIM):
- `cerebro.capture`;
- `tarefas.tarefas_criar`: nova no `hub-tarefas`, na entrega 3.

**Nunca**: qualquer ferramenta fora dessas listas, mesmo que apareça no `tools/list`. Isso inclui `cerebro.update_note`,
`delete_note`, `move_note`, `process_inbox_item` e tudo da Anotação, que nem tem token.

## API da tela (`/whatsapp/api/*`, login do núcleo, só administrador)

| Rota | Devolve |
|---|---|
| `GET /whatsapp/api/painel` | Incidentes abertos, avisos pendentes, `conta` (último envio, último erro, modelo aprovado ou não pelo último erro), janela aberta até quando, configuração presente (sim ou não por variável, nunca o valor) |
| `GET /whatsapp/api/mensagens?limite=50` | Últimas mensagens (direção, hora, texto, situação) |

## MCP do plug-in

Não tem na primeira versão (`mcp: null` no manifesto).
