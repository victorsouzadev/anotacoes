# Data Model: Melhorias do assistente no WhatsApp, terceira rodada

Sem tabela nova. `Esquema.Garantir` do SDK cria as colunas que faltam, com o valor padrão.

## whatsapp_confirmacoes (existente)

| Campo | Mudança |
|---|---|
| `Ferramenta` | Pode valer `lote` (de 2 a 3 itens). |
| `Argumentos` | Com `lote`, `{"itens":[{"ferramenta":"tarefas.tarefas_criar","argumentos":{…}}]}`. Cada item já passou pela lista fechada e pelo esquema. |
| `Resumo` | Com `lote`, "2 itens:" e uma linha "• <resumo>" por item. |
| `Resultado` | Com `lote`, os resultados dos itens, separados por linha (até 500 caracteres, como hoje). |

Regras: as da 042 e da correção de 29/11. Uso único, 10 minutos e SIM ou "não" valem para o lote inteiro. O assunto de
um lote é a junção dos assuntos dos itens.

## whatsapp_uso_ia (existente)

| Campo | Tipo | Regra |
|---|---|---|
| `Falhas` | int, não nulo, padrão 0 | +1 a cada chamada de IA que voltou nula, mesmo que a repetição dê certo. |

## whatsapp_mensagens (existente)

| Campo | Tipo | Regra |
|---|---|---|
| `TranscricaoMs` | int, nulo | Só na mensagem recebida de áudio: o tempo de baixar e transcrever. |

## whatsapp_avisos (existente)

Sem mudança. Os botões de adiar leem `Referencia` (id da tarefa), `Titulo` e `PrevistoPara`.

## Tarefa (hub-tarefas, existente)

Sem mudança. As leituras novas usam `Title`, `DueDate` e `LembreteMinuto`.
