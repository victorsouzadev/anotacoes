# Contrato: `scripts/vigia.sh`

## Execução

- Roda no cron do root a cada 5 minutos, com `flock -n /run/notas-vigia.lock`. Se outra conferência ainda estiver rodando,
  sai com código 0.
- Termina em até 30 s: cada `curl` tem `-m 10`, e o `docker inspect` roda uma vez só, para todos os contêineres.
- Sempre sai com código 0, mesmo quando uma conferência ou o envio falha, para o cron não mandar e-mail. O registro vai
  para `/var/log/notas-vigia.log`, uma linha por evento e sem segredo.
- `NOTAS_VIGIA_SO_FUNCOES=1` só carrega as funções, para os testes (o mesmo padrão do `tetos.sh`).

## Configuração

| Variável | Padrão | Origem |
|---|---|---|
| `BASE_DIR` | `/opt/notas-vps` | ambiente |
| `VIGIA_ESTADO` | `$BASE/data/db/vigia.json` | ambiente |
| `VIGIA_JANELA` | `$BASE/data/db/whatsapp-janela.json` | ambiente |
| `VIGIA_ENV` | `$BASE/data/plugins/env/whatsapp.env` | ambiente |
| `VIGIA_HUB_URL` | `https://$HUB_DOMINIO/api/health` | `HUB_DOMINIO` do `.env` do núcleo |
| `VIGIA_DISCO_MAX` | `85` | ambiente |
| `VIGIA_MEMORIA_MIN_MB` | `150` | ambiente |
| `VIGIA_SWAP_MIN_LIVRE` | `10` (%) | ambiente |
| `VIGIA_BACKUP_MAX_H` | `36` | ambiente |
| `VIGIA_TETO_24H` | `20` | ambiente |
| `VIGIA_IGNORAR` | vazio | Nomes de contêiner separados por espaço, para desligar a vigia de um deles. |

Do `whatsapp.env`, a vigia lê só `WHATSAPP_TOKEN`, `WHATSAPP_NUMERO_ID`, `WHATSAPP_DESTINO`, `WHATSAPP_MODELO` e
`WHATSAPP_GRAPH_VERSAO`, com `sed -n 's/^NOME=//p'`. Nunca faz `source` do arquivo.

Sem token, número ou destino, a vigia confere e grava o estado do mesmo jeito. Os avisos ficam `pendente` e
`conta.ultimoErro` passa a `{ codigo: "config", resumo: "WhatsApp não configurado" }`.

## Funções puras (testadas em `scripts/tests/vigia.test.sh`)

| Função | Entrada | Saída |
|---|---|---|
| `problemas_vistos` | Saídas fixas de `docker inspect`, `df`, `/proc/meminfo`, os JSONs de backup e o código do `curl` | Linhas `chave<TAB>detalhe` |
| `avancar_estado` | `vigia.json` atual, problemas vistos, `agora` | `vigia.json` novo, com os avisos novos em `pendente` |
| `texto_do_aviso` | Aviso | Texto livre em pt-BR, com horários em `America/Sao_Paulo` e formato `dd/mm HH:MM` |
| `parametro_do_modelo` | Aviso | Resumo de uma linha com até 900 caracteres |
| `forma_de_envio` | `whatsapp-janela.json`, `agora` | `texto` se `agora < ultimaDoDono + 23h50`; senão `modelo` |
| `aplicar_teto` | `envios24h`, avisos pendentes, `agora` | Os avisos que saem agora e os que vão para `resumoAcumulado` |

## Envio

```text
printf 'Authorization: Bearer %s\n' "$TOKEN" | curl -sS -m 10 -H @- -H 'Content-Type: application/json' \
  -d @corpo.json "https://graph.facebook.com/$VERSAO/$NUMERO_ID/messages"
```

- **Texto**: `{"messaging_product":"whatsapp","to":"<DESTINO>","type":"text","text":{"body":"<texto>"}}`.
- **Modelo**: `{"messaging_product":"whatsapp","to":"<DESTINO>","type":"template","template":{"name":"<MODELO>","language":{"code":"pt_BR"},"components":[{"type":"body","parameters":[{"type":"text","text":"<resumo>"}]}]}}`.
- **Sucesso**: HTTP 200 com `messages[0].id`, que vira `metaId`; o aviso passa a `enviado`.
- **Falha**: o aviso continua `pendente` e `tentativas` sobe. `conta.ultimoErro` recebe só `error.code` e uma frase fixa
  para esse código, nunca o corpo da resposta.

## Exemplo de mensagens

- **Começo**: "⚠️ Servidor do hub: 2 problemas desde 28/11 14:05. • Hub fora do ar. • viihmimos-web-1 unhealthy.
  Responda *detalhes* para ver mais."
- **Fim**: "✅ Resolvido: hub de volta às 14:22 (17 min fora)."
- **Lembrete**: "⏰ Ainda aberto há 24 h: viihmimos-web-1 unhealthy desde 27/11 09:10."
- **Resumo**: "📋 Passou do limite de 20 avisos em 24 h. Resumo: 6 quedas do hub (a mais longa, 12 min); disco 87%."
