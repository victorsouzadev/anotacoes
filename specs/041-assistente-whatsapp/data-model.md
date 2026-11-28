# Data Model: 041 assistente no WhatsApp e avisos do servidor

Há dois lugares de dados:
- **Vigia**: arquivos JSON no host, em `data/db/`, porque precisam funcionar sem o Postgres.
- **Plug-in**: o schema `whatsapp` no banco `hub`.

## Vigia: `data/db/vigia.json`

Só a vigia grava esse arquivo, numa troca atômica (`mktemp` seguido de `mv`). O plug-in só lê.

### Incidente (`incidentes[chave]`)

| Campo | Tipo | Regra |
|---|---|---|
| `chave` | texto | `hub`, `disco`, `memoria`, `backup`, `backup-externo` ou `conteiner:<nome>`. Única. |
| `estado` | enum | `suspeito`, `aberto`, `recuperando` ou `fechado` |
| `detalhe` | texto | Última descrição vista ("unhealthy há 3 conferências", "disco 91%"), com até 200 caracteres e sem segredo. |
| `vistoEm` | data UTC | Primeira conferência que viu o problema. |
| `abertoEm` | data UTC ou nulo | Quando passou a `aberto` (segunda conferência). O aviso diz "desde `vistoEm`". |
| `fechadoEm` | data UTC ou nulo | Quando passou a `fechado`. |
| `conferencias` | inteiro | Conferências seguidas com o problema. |
| `ultimoAviso` | data UTC ou nulo | Último aviso de começo ou de lembrete. |
| `historico` | lista | As últimas 6 conferências (`em`, `detalhe`), para o comando "detalhes". |

**Transições** (FR-002, FR-003):

| De | Evento | Para | Aviso |
|---|---|---|---|
| (nenhum) | problema visto | `suspeito` | não |
| `suspeito` | visto de novo | `aberto` | começo |
| `suspeito` | não visto | (removido) | não (SC-003) |
| `aberto` | visto e `agora - ultimoAviso >= 24 h` | `aberto` | lembrete |
| `aberto` | não visto | `recuperando` | não |
| `recuperando` | visto | `aberto` | não |
| `recuperando` | não visto | `fechado` | fim, com a duração `fechadoEm - vistoEm` |
| `fechado` | 30 dias depois | (removido) | não |

### Aviso (`avisos[]`, os últimos 100)

| Campo | Tipo | Regra |
|---|---|---|
| `id` | texto | `aaaammddhhmm-n` |
| `tipo` | enum | `comeco`, `fim`, `lembrete` ou `resumo` |
| `chaves` | lista de texto | Incidentes cobertos. Vários na mesma mensagem (FR-004). |
| `texto` | texto | Texto livre completo. |
| `forma` | enum ou nulo | `texto` ou `modelo`, decidida no envio. |
| `situacao` | enum | `pendente`, `enviado` ou `falhou`. `falhou` é usado quando ele é juntado a outro depois de 24 h. |
| `tentativas` | inteiro | Sobe a cada envio que falha. |
| `criadoEm` / `enviadoEm` | data UTC | |
| `metaId` | texto ou nulo | O `wamid` da resposta da Meta. |

### Conta e controle

| Campo | Tipo | Regra |
|---|---|---|
| `conta.ultimoEnvioOk` | data UTC ou nulo | |
| `conta.ultimoErro` | objeto ou nulo | `{ em, codigo, resumo }`, sem o corpo da resposta e sem o token. |
| `envios24h` | lista de datas | Horários dos envios bem-sucedidos nas últimas 24 h (teto de 20, FR-008). |
| `resumoAcumulado` | lista de texto | Avisos que passaram do teto. Saem num aviso `resumo`. |
| `fotografia` | objeto | Última conferência: `em`, disco %, memória livre MB, swap %, contêineres com problema, idade do backup. É o que o comando "status" mostra. |
| `versao` | inteiro | `1` |

## Janela: `data/db/whatsapp-janela.json`

Só o plug-in grava esse arquivo, numa troca atômica. A vigia só lê.

| Campo | Tipo | Regra |
|---|---|---|
| `ultimaDoDono` | data UTC | Última mensagem recebida do número do dono. A janela vai até `ultimaDoDono + 24 h`. |
| `waId` | texto (dígitos) | O número do dono como a Meta mandou nessa mensagem. A vigia envia os avisos para ele, porque o celular do Brasil pode vir sem o nono dígito, e o `WHATSAPP_DESTINO` com o 9 não recebe. Só vale se for o mesmo número do destino, com ou sem o 9. |

## Plug-in: schema `whatsapp`

### `whatsapp_mensagens` (Mensagem da conversa)

| Coluna | Tipo | Regra |
|---|---|---|
| `id` | uuid | PK |
| `meta_id` | texto | Único (FR-011). Vale para recebidas e enviadas. |
| `direcao` | enum | `recebida` ou `enviada` |
| `do_dono` | booleano | Falso: `texto` fica nulo e `numero` mascarado (R9). |
| `numero` | texto | Mascarado quando não é do dono. |
| `tipo` | texto | `text`, `image`, `audio`, `document`... |
| `texto` | texto ou nulo | Já passado pela limpeza de segredos (R11), com até 4.096 caracteres. |
| `situacao` | enum | Recebida: `recebida`, `processada` ou `ignorada`. Enviada: `enviada`, `entregue`, `lida` ou `falhou`. |
| `criada_em` | timestamptz | Indexada. As linhas mais velhas que 30 dias são apagadas (FR-018). |

### `whatsapp_confirmacoes` (Confirmação pendente)

| Coluna | Tipo | Regra |
|---|---|---|
| `id` | uuid | PK |
| `mensagem_id` | uuid | FK para `whatsapp_mensagens`: o pedido do dono. |
| `ferramenta` | texto | Da lista de gravações permitidas ([conversa.md](contracts/conversa.md)). |
| `argumentos` | jsonb | Já validados. |
| `resumo` | texto | O que foi mostrado ao dono. |
| `criada_em` / `expira_em` | timestamptz | `expira_em = criada_em + 10 min` (FR-014). |
| `usada_em` | timestamptz ou nulo | Marcada uma vez só, por `UPDATE ... WHERE usada_em IS NULL` (SC-006). |
| `cancelada_em` | timestamptz ou nulo | Por outra mensagem do dono ou pelo prazo. |
| `resultado` | texto ou nulo | Retorno resumido da ferramenta. |

Índice único parcial: no máximo uma confirmação com `usada_em IS NULL AND cancelada_em IS NULL`.

### Janela de atendimento

Não tem tabela: é `max(criada_em)` das mensagens `recebida` com `do_dono`, espelhada em `whatsapp-janela.json` para a
vigia.
