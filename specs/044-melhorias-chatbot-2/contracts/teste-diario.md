# Teste diário de ponta a ponta

## Pedido (vigia → webhook)

- **Quando**: uma vez por dia, na primeira rodada depois das 4h de Brasília.
- **Para onde**: `POST https://<host do hub>/whatsapp/webhook`, com `X-Hub-Signature-256`, um HMAC-SHA256 do corpo com
  `WHATSAPP_SEGREDO_APP`.
- **Corpo**: o mesmo formato da Meta, com uma mensagem de texto:
  - `from`: `WHATSAPP_DESTINO`;
  - `id`: `teste-e2e-<aaaa-mm-dd>`;
  - `text.body`: `ping-teste`;
  - `metadata.phone_number_id`: `WHATSAPP_NUMERO_ID`.

## Plug-in

- O id com prefixo `teste-e2e-` passa por tudo: assinatura, filtro do número, gravação e fila.
- O `Atendente` responde `pong` sem IA, e o envio não vai à Meta.
- Grava `/data/db/whatsapp-teste.json`:
  `{ "id": "<id>", "ok": true|false, "etapa": "resposta"|"<onde parou>", "em": "<UTC>" }`.
- Apaga a mensagem do teste e a resposta do histórico. Não mexe na janela de 24 h nem nos botões abertos.

## Vigia

- 90 s depois do pedido, a vigia lê o arquivo.
- Com o id do dia e `ok: true`, fecha o incidente `whatsapp:teste`.
- Com outro id, com `ok: false`, sem arquivo, ou com o webhook respondendo diferente de 200, abre o incidente
  `whatsapp:teste` com o motivo.
- Avisa uma vez quando quebra e uma vez quando volta, como os outros incidentes da 041.
- Sem `WHATSAPP_SEGREDO_APP` no ambiente da vigia, o teste não roda e não abre incidente.
