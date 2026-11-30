# Quickstart: validar a 045

**Pré-requisitos**:
- hub-tarefas e hub-whatsapp nas versões da 045 no `plugins.lock`, com o deploy feito;
- o número do dono com a janela de 24 h aberta (mande "status" antes).

| Passo | Esperado | Requisitos |
|---|---|---|
| Criar 2 lembretes para amanhã e perguntar "quais são os meus lembretes pra amanhã?" | Os 2 com a hora, numa resposta só; a tela mostra 1 consulta (`tarefas_agenda`) | FR-001, FR-002, SC-001 |
| Áudio: "me lembra amanhã às 7 da daily e às 8 de acordar" | Uma confirmação com 2 itens; *Gravar* responde 2 linhas "Feito" | FR-011, FR-012, SC-004 |
| Esperar um lembrete e tocar *+1 hora*, depois *Gravar* | O lembrete volta 1 h depois | FR-014, FR-015, SC-005 |
| "Minhas tarefas?" com 3 abertas | Lista; escolher uma mostra *Concluir*, *Amanhã*, *Próxima semana*; *Concluir* + *Gravar* conclui | FR-016 a FR-018, SC-006 |
| Abrir `/whatsapp/` | "Como o bot está" mostra a média da transcrição e as falhas da IA do dia | FR-005, FR-010, SC-007 |

**Testes automáticos**:
- `dotnet test` no hub-tarefas e no hub-whatsapp, com `HUB_PG_TESTE`;
- os mesmos testes de novo com `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
