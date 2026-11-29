# Contrato: chamadas novas à Cloud API da Meta (plug-in `whatsapp`)

Todas usam `https://graph.facebook.com/<WHATSAPP_GRAPH_VERSAO>/` com o `WHATSAPP_TOKEN` no cabeçalho, como na 041. O
token nunca vai para o log.

## Lida e digitando (R1)

`POST /<NUMERO_ID>/messages`

```json
{ "messaging_product": "whatsapp", "status": "read", "message_id": "<wamid da mensagem do dono>",
  "typing_indicator": { "type": "text" } }
```

Resposta 200 `{"success": true}`. Uma falha vira um `Warning` com o código e não interrompe a resposta.

## Confirmação com botões (R2)

`POST /<NUMERO_ID>/messages`

```json
{ "messaging_product": "whatsapp", "to": "<waId>", "type": "interactive",
  "interactive": { "type": "button",
    "body": { "text": "Vou gravar <resumo>. Toque em *Gravar* ou responda *SIM* em até 10 minutos." },
    "action": { "buttons": [
      { "type": "reply", "reply": { "id": "conf:<id>:gravar", "title": "Gravar" } },
      { "type": "reply", "reply": { "id": "conf:<id>:cancelar", "title": "Cancelar" } } ] } } }
```

O corpo tem até 1.024 caracteres, e o resumo é cortado antes disso.

Toque no botão, no webhook (`messages[]`):

```json
{ "id": "wamid...", "from": "5594...", "type": "interactive",
  "interactive": { "type": "button_reply", "button_reply": { "id": "conf:<id>:gravar", "title": "Gravar" } } }
```

Vira uma `Mensagem` com tipo `button`, `texto = title` e o id do botão disponível para o `Atendente`.

## Mídia de áudio (R8)

Webhook (`messages[]`): `{ "type": "audio", "audio": { "id": "<media-id>", "mime_type": "audio/ogg; codecs=opus",
"voice": true } }`.

1. `GET /<media-id>` → `{ "url": "...", "mime_type": "...", "file_size": 12345 }`.
2. `GET <url>` com o mesmo token → os bytes do áudio.

São aceitos `audio/ogg` e `audio/mpeg` com `file_size` até 2 MB. Fora disso, ou com erro, o dono recebe a explicação e
nada é executado.

## Nova tentativa (R3)

Vale para todo envio de resposta (texto ou botões):

| Situação | Repete? |
|---|---|
| HTTP 5xx, 429, erro de rede ou prazo (10 s) | sim, até 2 vezes (espera de 1 s e depois 3 s) |
| Código da Meta `1`, `2`, `4`, `80007`, `130429`, `131000`, `131016` | sim |
| Outros códigos (`131030`, `131047`, `10`, `100`, `190`...) | não |

A resposta que falha de vez fica `falhou`, com o código no último erro da tela (FR-020 da 041).
