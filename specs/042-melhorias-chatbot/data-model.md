# Data Model: 042 melhorias do assistente no WhatsApp

Tudo fica no schema `whatsapp`, criado pelo `Esquema.Garantir`. Só há tabelas e colunas novas, nada é apagado.

## `whatsapp_mensagens` (Mensagem, da 041)

| Campo | Mudança |
|---|---|
| `tipo` | Novos valores: `audio` (o `texto` guarda a transcrição já limpa) e `button` (o `texto` guarda o título do botão: `Gravar` ou `Cancelar`). |
| `referencia` | **Nova**, texto ou nulo. Id do botão tocado (`conf:<id>:gravar`) ou da mídia do áudio, que fica nulo depois da transcrição. |

Regra do histórico para a IA (FR-005): entram as recebidas do dono e as enviadas com `situacao` em `enviada`,
`entregue` ou `lida`.

## `whatsapp_confirmacoes` (Confirmação, da 041)

| Campo | Mudança |
|---|---|
| `com_botoes` | **Nova**, booleano, `false` por padrão. `true` quando a confirmação saiu com os botões. |

Os ids dos botões são `conf:<id>:gravar` e `conf:<id>:cancelar`. Um botão com id que não é o da confirmação aberta é
ignorado com a resposta "Essa confirmação venceu ou já foi usada; nada foi gravado." As regras de uso único e prazo da
041 não mudam.

## `whatsapp_uso_ia` (Contador de IA) — nova

| Coluna | Tipo | Regra |
|---|---|---|
| `dia` | date | PK. Dia no horário de Brasília. |
| `chamadas` | inteiro | Incremento atômico a cada chamada à IA (conversa, transcrição, resumo). |

Linhas com mais de 30 dias são apagadas pela `Limpeza` da 041.

## `whatsapp_preferencias` (Preferência) — nova

| Coluna | Tipo | Regra |
|---|---|---|
| `chave` | texto | PK. Hoje só `resumo`. |
| `valor` | texto (JSON) | `{"ligado": bool, "ultimoEnvio": "yyyy-MM-dd" ou null, "ultimaTentativa": "yyyy-MM-dd" ou null, "ultimoMotivo": texto ou null}`. |
| `atualizada_em` | timestamptz | |

Transições do resumo:

| Estado | Evento | Resultado |
|---|---|---|
| desligado | "resumo liga" | ligado |
| ligado | "resumo desliga" | desligado |
| ligado, sem tentativa hoje, 07:00–07:59 | janela aberta | envia; `ultimoEnvio = hoje` |
| ligado, sem tentativa hoje, 07:00–07:59 | janela fechada | não envia; `ultimaTentativa = hoje`, `ultimoMotivo = "janela fechada"` |

## Configuração nova (`data/plugins/env/whatsapp.env`)

| Variável | Padrão | Uso |
|---|---|---|
| `WHATSAPP_IA_TETO` | `200` | Teto diário de chamadas à IA (FR-009). |
