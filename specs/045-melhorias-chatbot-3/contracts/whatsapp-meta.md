# Contrato: botões e lista (Meta)

Complementa os contratos da [042](../../042-melhorias-chatbot/contracts/whatsapp-meta.md) e da
[044](../../044-melhorias-chatbot-2/contracts/whatsapp-meta.md).

## Lembrete sozinho (US5)

Mensagem `interactive.button` com 3 botões:

| id | título |
|---|---|
| `feito:<aviso, N>` | Feito |
| `adiar:<aviso, N>:1h` | +1 hora |
| `adiar:<aviso, N>:amanha` | Amanhã |

`adiar:` abre a confirmação de `tarefas.tarefas_editar` com:
- `id` = `Aviso.Referencia`;
- `titulo_atual` = `Aviso.Titulo`;
- `data` e `hora` calculadas de `Aviso.PrevistoPara` + 1 h ou + 1 dia, em Brasília.

Aviso inexistente ou sem tarefa: "Essa confirmação venceu ou já foi usada; nada foi gravado."

## Lista de tarefas (US6)

- Linhas `tarefa:<id da tarefa>`. O `list_reply` chega como `lista:tarefa:<id>` e não vai para a IA.
- Resposta: "*<título completo>*, <data e hora ou 'sem data'>. O que faço?", com 3 botões:

| id | título |
|---|---|
| `tarefa:<id>:concluir` | Concluir |
| `tarefa:<id>:amanha` | Amanhã |
| `tarefa:<id>:semana` | Próxima semana |

Cada botão chama `tarefas_obter(id)` e abre a confirmação de `tarefas_editar`:
- **concluir**: `concluida: true`;
- **amanha**: data = hoje + 1;
- **semana**: data = data da tarefa + 7, ou hoje + 7 sem data.

As duas últimas mantêm a hora. Se `tarefas_obter` der erro, a resposta diz que a tarefa não foi encontrada.
