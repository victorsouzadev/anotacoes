# Data Model: 044 melhorias do assistente no WhatsApp

## hub-tarefas: `tasks_items` (coluna nova)

| Campo | Tipo | Regra |
|---|---|---|
| LembreteMinuto | inteiro, nulo | 0–1439, minutos depois da meia-noite de Brasília. Só vale com `DueDate`. Nulo = sem lembrete |

O lembrete é devido quando: `DueDate` (dia em Brasília) + `LembreteMinuto` ≤ agora, a tarefa não está concluída nem
apagada. As telas e o app ignoram o campo; o `PUT` de sincronização não o recebe, então não o apaga.

## hub-financas: `financas_transacoes` (sem coluna nova)

O lançamento do bot é uma `Transacao` comum com:
- `OrigemExterna = "whatsapp"`;
- `IdExterno` igual ao id da confirmação do WhatsApp, único por usuário e origem pelo índice que já existe;
- `Tipo = Despesa` e `Status = Confirmado`;
- `TextoOriginal` com o estabelecimento.

O desfazer só vale para `OrigemExterna = "whatsapp"`, `CriadoEm` ≥ agora − 10 min, e só para o mais recente.

## hub-whatsapp: `whatsapp_avisos` (nova)

| Campo | Tipo | Regra |
|---|---|---|
| Id | Guid | |
| Tipo | texto | `lembrete`, `dia`, `orcamento`, `teto` |
| Chave | texto, único | ver research R2; impede repetir |
| Texto | texto ≤ 1000 | já pronto para o WhatsApp, sem segredo |
| Referencia | texto, nulo | id da tarefa (botão *Feito*) |
| PrevistoPara | data UTC | hora em que devia sair |
| Situacao | texto | `pendente`, `enviado`, `no-resumo`, `aguardando-resposta`, `aguardando-janela`, `descartado` |
| EnviadoEm | data UTC, nula | |
| MetaId | texto, nulo | da mensagem que levou o aviso |
| CriadoEm | data UTC | |

Transições:

```text
pendente → enviado                     (janela aberta, fora do silêncio)
pendente → no-resumo                   (silêncio, ou mais de 12 h de atraso)
pendente → aguardando-resposta         (fora da janela, modelo aceito)  → enviado na próxima mensagem do dono
pendente → aguardando-janela           (fora da janela, sem modelo)      → enviado na próxima mensagem do dono
no-resumo → enviado                    (no resumo da manhã)
pendente → descartado                  (tarefa concluída ou apagada antes da hora)
```

Limpeza: 30 dias, como as mensagens.

## hub-whatsapp: `whatsapp_mensagens` (colunas novas)

| Campo | Tipo | Regra |
|---|---|---|
| Citada | texto ≤ 200, nulo | `context.id` da Meta na recebida |
| RespondeA | Guid, nulo | na enviada, a recebida que ela responde |
| DuracaoMs | inteiro, nulo | da recebida (CriadaEm) até o envio |
| ForaDaJanela | bool | enviada fora da janela de 24 h (modelo) |
| ErroCodigo | texto ≤ 20, nulo | código da Meta, também do status `failed` tardio |

## hub-whatsapp: `whatsapp_uso_ia` (colunas novas)

| Campo | Tipo | Regra |
|---|---|---|
| Tokens | inteiro | soma do dia |
| CustoUsd | decimal | soma do dia (do provedor, ou tokens × preço) |

## hub-whatsapp: `whatsapp_preferencias` (chave nova)

`avisos`: `{ ligado: bool }`. O padrão é ligado. Lembretes pedidos e resumo não dependem dela (FR-009).

## Arquivo `/data/db/whatsapp-teste.json`

`{ "id": "teste-e2e-2026-11-30", "ok": true, "etapa": "resposta", "em": "2026-11-30T07:10:03Z" }`. Lido pela vigia.
