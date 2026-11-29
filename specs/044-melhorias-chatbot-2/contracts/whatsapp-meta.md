# Cloud API da Meta: o que a 044 passa a usar

## Recebido (webhook)

| Tipo | Campos lidos | Vira |
|---|---|---|
| `image` | `image.id`, `image.mime_type`, `image.caption?` | mensagem `image`; `Referencia` = id da mídia, `Texto` = legenda |
| `document` | `document.id`, `document.mime_type`, `document.filename`, `document.caption?` | mensagem `document` (só `application/pdf`; outro tipo responde que não lê) |
| `interactive.list_reply` | `id`, `title` | mensagem `button` com `Referencia = lista:<id>`; texto "Escolhi: <title>" |
| qualquer um com `context.id` | `context.id` | `Mensagem.Citada` |

## Enviado

- **Lista**: `type: interactive`, `interactive.type: list`, até 10 linhas (`id` ≤ 200, `title` ≤ 24, `description` ≤ 72).
  O botão da lista diz "Escolher".
- **Lembrete com *Feito***: os botões de resposta da 042, com id `feito:<id do aviso>` (o aviso guarda a tarefa). O toque abre a confirmação
  `concluir a tarefa "<título>"`.
- **Modelo `aviso_hub`** (Utilidade, `pt_BR`): corpo "Você tem um aviso do hub às {{1}}. Responda esta mensagem para
  ver." `{{1}}` é a hora (HH:mm). O nome vem de `WHATSAPP_MODELO_AVISO`; vazio = não usa modelo.
- **Erros que mantêm o aviso esperando a janela**: `131047` (fora da janela), `131042` (pagamento), `132000`–`132015`
  (modelo), `131026`.

## Mídia

`GET /<media-id>` com o token devolve a URL, e o download também usa o token (como o áudio da 042). Teto de 10 MB.
A mídia não é gravada no plug-in.
