# Contrato: webhook da Meta (`/whatsapp/webhook`)

São rotas públicas, sem login do hub, servidas pelo plug-in `whatsapp` atrás do Caddy, em
`https://cerebro.vsitefy.com.br/whatsapp/webhook`. Têm limite de 120 chamadas por minuto, e o corpo pode ter até 256 KB.

## `GET /whatsapp/webhook` (verificação)

| Parâmetro | Regra |
|---|---|
| `hub.mode` | precisa ser `subscribe` |
| `hub.verify_token` | igual a `WHATSAPP_VERIFICACAO`, comparado em tempo constante |
| `hub.challenge` | devolvido como `text/plain` |

| Resposta | Quando |
|---|---|
| 200 + challenge | tudo certo |
| 403 | modo ou token errado |
| 503 | `WHATSAPP_VERIFICACAO` vazio |

## `POST /whatsapp/webhook` (eventos)

- **Cabeçalho**: `X-Hub-Signature-256: sha256=<hex>`, o HMAC-SHA256 do corpo cru com `WHATSAPP_SEGREDO_APP`. A
  comparação é em tempo constante.
- **Respostas**:
  - 401 para assinatura ausente ou errada: nada é processado, só um contador (FR-009).
  - 200 em todo outro caso, inclusive para um corpo que o plug-in não entende, para a Meta não reenviar.
  - 503 com `WHATSAPP_SEGREDO_APP` vazio.
- **Corpo usado** (o resto é ignorado):

```json
{ "entry": [ { "changes": [ { "field": "messages", "value": {
    "metadata": { "phone_number_id": "..." },
    "messages": [ { "id": "wamid...", "from": "5594...", "timestamp": "1764...", "type": "text", "text": { "body": "..." } } ],
    "statuses": [ { "id": "wamid...", "status": "delivered|read|failed", "timestamp": "..." } ]
} } ] } ] }
```

- **Regras**:
  - Com `phone_number_id` diferente de `WHATSAPP_NUMERO_ID`, o evento é ignorado.
  - Para cada `messages[]`: `INSERT ... ON CONFLICT (meta_id) DO NOTHING`. Só as linhas novas vão para a fila (FR-011).
  - Se `from` não é `WHATSAPP_DESTINO`, a mensagem é gravada como `ignorada`, mascarada e sem texto, e não tem resposta
    (FR-010).
  - Se é do dono, atualiza `whatsapp-janela.json` e vai para a fila.
  - Para cada `statuses[]`, atualiza a `situacao` da mensagem enviada com esse `meta_id`.
- **Tempo**: a resposta sai antes de qualquer chamada à IA ou aos MCPs (meta: menos de 1 s).

## Envio das respostas (plug-in → Meta)

É o mesmo `POST /<versao>/<NUMERO_ID>/messages` da vigia, só com `type: text`, porque a conversa está sempre dentro da
janela. O `wamid` devolvido é gravado como mensagem `enviada`.
