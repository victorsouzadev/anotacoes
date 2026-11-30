# Contrato: ferramentas novas

## hub-tarefas (MCP, só leitura)

### `tarefas_agenda`

Entrada:

| Argumento | Tipo | Regra |
|---|---|---|
| `de` | string `yyyy-MM-dd`, opcional | Padrão: hoje (Brasília). |
| `ate` | string `yyyy-MM-dd`, opcional | Padrão: igual a `de`. Até 31 dias depois de `de`; antes de `de` é erro. |

Saída: um array JSON, em ordem de data e hora (as sem hora por último no dia):

```json
[{ "id": "…", "titulo": "Verificar o conteúdo para daily", "data": "2026-11-30", "hora": "07:00" },
 { "id": "…", "titulo": "Limpar a casa", "data": "2026-11-30", "hora": null }]
```

Só tarefas abertas e não apagadas, do usuário do token.

### `tarefas_obter`

Entrada: `id` (string). Saída: `{ "id", "titulo", "data", "hora", "concluida" }`. Se a tarefa não existir ou estiver
apagada, devolve o erro "tarefa não encontrada".

## hub-whatsapp (local)

### `whatsapp.tarefas_para_agir`

Para a IA: "Mostra as tarefas como lista para o dono tocar e concluir ou adiar. Use quando ele perguntar pelas tarefas e
houver de 2 a 10."

| Argumento | Tipo | Regra |
|---|---|---|
| `pergunta` | string | Texto da mensagem, até 1.024 caracteres (pode trazer o resumo). |
| `tarefas` | array de 2 a 10 `{id, titulo, data?}` | O `id` vem das leituras do Tarefas. |

Vira a lista interativa:
- linha `tarefa:<id>`;
- título cortado em 24 caracteres;
- descrição com a data (dd/MM) e a hora, se houver.

Não grava.

### Leituras permitidas

`tarefas.tarefas_agenda` e `tarefas.tarefas_obter` entram em `Permitidas.Leitura`.
