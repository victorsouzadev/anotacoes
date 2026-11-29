# Quickstart: 044 melhorias do assistente no WhatsApp

Pré-requisitos: as quatro versões novas no `plugins.lock` (tarefas, financas, cerebro, whatsapp) e o núcleo com a vigia
nova. Os cenários são feitos no celular do dono, com a janela de 24 h aberta (mande "oi" antes).

| # | Cenário | Esperado |
|---|---|---|
| 1 | "me lembra daqui a 3 minutos de testar o lembrete" → *Gravar* | tarefa nova com horário; em 3 min chega "⏰ Testar o lembrete" com *Feito* |
| 2 | Tocar em *Feito* → *Gravar* | a tarefa fica concluída nas Tarefas |
| 3 | Lembrete para as 23h de hoje | nada às 23h; o lembrete aparece no resumo da manhã |
| 4 | Duas tarefas vencendo hoje, abertas | às 18h, uma mensagem com as duas |
| 5 | Lançar um gasto que leva uma categoria acima de 80% | aviso de 80% uma vez no mês |
| 6 | Foto de um cupom → *Gravar* | lançamento nas Finanças com o valor do cupom, origem WhatsApp |
| 7 | "desfaz o último" → *Gravar* | o lançamento do cenário 6 some |
| 8 | "gastei 30 no mercado" | confirmação "lançar R$ 30,00 em Alimentação, hoje" |
| 9 | Responder citando o lembrete do cenário 1 com "adia pra sexta" | confirmação da tarefa certa com a data de sexta |
| 10 | "conclui a tarefa teste" com duas parecidas | lista com as duas; tocar numa leva à confirmação |
| 11 | Mandar um PDF | pergunta se guarda no Cérebro; *Gravar* cria a captura com o texto |
| 12 | Tela do WhatsApp no hub | tempo médio e p95, uso e custo de IA, erros da Meta, dentro e fora da janela |
| 13 | Teste diário (rodar a vigia com o horário forçado) | `whatsapp-teste.json` com `ok: true`; sem incidente |
| 14 | `avisos desliga` | os avisos das 18h e de orçamento param; o lembrete pedido continua |

Testes automáticos: `dotnet test` em cada plug-in (com `HUB_PG_TESTE`, normal e invariante) e
`python3 -m unittest discover -s scripts/tests -p 'test_*.py'` no núcleo.
