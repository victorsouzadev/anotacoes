# Contrato: `POST /api/core/whatsapp/sessao` (núcleo)

Emite tokens curtos em nome do dono para o plug-in `whatsapp`, que recebe mensagens da Meta sem login.

## Pedido

- `Authorization: Bearer <HUB_SEGREDO_SERVICO do plug-in>`. O `PluginDoServico` precisa resolver para `whatsapp`;
  qualquer outro plug-in recebe 401.
- O corpo é vazio. O plug-in não escolhe o usuário nem a audiência.

## Resposta 200

```json
{
  "usuario": "<id do usuário>",
  "expiraEm": "2026-11-28T17:05:00Z",
  "tokens": { "whatsapp": "ey...", "financas": "ey...", "tarefas": "ey...", "cerebro": "ey..." }
}
```

- Os tokens são ES256 do emissor do núcleo, com `sub` do usuário cujo e-mail é `HUB_WHATSAPP_DONO`. `aud` é a chave do
  mapa, `exp` vem 5 minutos depois, e cada token tem `jti` próprio.
- A lista de audiências é fixa no código (`AudienciasDoWhatsapp`). `anotacao` nunca entra.
- Só entram as audiências dos plug-ins ligados no `plugins.lock`. Um plug-in desligado não aparece no mapa.

## Outras respostas

| Código | Quando |
|---|---|
| 401 | sem segredo, segredo de outro plug-in ou segredo desconhecido |
| 404 | `HUB_WHATSAPP_DONO` vazio ou sem usuário com esse e-mail |
| 429 | mais de 30 pedidos por minuto (o plug-in guarda os tokens até 30 s antes de vencerem) |

## Uso pelo plug-in

- **IA**: o token `whatsapp` entra em `IaDoHub.ObterConfiguracao(token, usuario)` (SDK 1.8.0), que chama `/api/core/ia`.
  O manifesto do plug-in tem `usaIa: true`.
- **MCP**: `POST https://<núcleo>/<id>/mcp`, com o token daquela audiência (JSON-RPC `tools/list` e `tools/call`).
- Nenhum token vai para log, para o banco ou para a IA.

## Testes (`Notas.Api.Tests/WhatsappNucleoTests.cs`)

- O segredo do `whatsapp` recebe os tokens, com o `sub` do dono, as audiências certas e `exp` de 5 minutos ou menos.
- O segredo de outro plug-in recebe 401.
- Sem `HUB_WHATSAPP_DONO`, a resposta é 404.
- `anotacao` nunca aparece, mesmo ligada.
- Um plug-in desligado fica fora do mapa.
