# Contrato: ferramenta MCP `tarefas_criar` (`hub-tarefas`)

É uma ferramenta nova no MCP do plug-in de tarefas (`/tarefas/mcp`), com o mesmo login das outras (token de audiência
`tarefas`).

## `tools/list`

```json
{ "name": "tarefas_criar",
  "description": "Cria uma tarefa na lista padrão do usuário. Grava: só com confirmação do dono.",
  "inputSchema": { "type": "object", "required": ["titulo"],
    "properties": {
      "titulo": { "type": "string", "description": "Título da tarefa, até 200 caracteres" },
      "data": { "type": "string", "description": "Data de vencimento no formato yyyy-MM-dd (opcional)" } } } }
```

## `tools/call`

| Situação | Resultado |
|---|---|
| Título válido, data ausente ou válida | Cria a tarefa do usuário do token (o `sub`) e devolve `{"id": "...", "titulo": "...", "data": "yyyy-MM-dd" ou null}`. |
| Título vazio ou com mais de 200 caracteres | `isError: true`, "titulo obrigatório, até 200 caracteres" |
| Data fora de `yyyy-MM-dd` | `isError: true`, "data no formato yyyy-MM-dd" |

A ferramenta não apaga nem altera tarefas. A tarefa entra onde o app de Tarefas espera uma tarefa nova sem lista
escolhida.

## Testes (no `hub-tarefas`)

- A tarefa criada aparece na listagem do mesmo usuário e não aparece na de outro.
- Título vazio e data inválida dão erro, e nada é gravado.
- `tools/list` traz `tarefas_criar` com o esquema acima.
