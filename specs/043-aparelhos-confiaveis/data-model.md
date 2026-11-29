# Data Model: Aparelhos confiáveis

## `core_aparelhos` (nova, schema `nucleo`)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | texto (GUID) | chave |
| `UsuarioId` | texto | dono; FK em `users`, apaga em cascata; índice |
| `Nome` | texto, até 60 | obrigatório; deduzido do cliente ou informado; editável |
| `Tipo` | texto | `navegador` ou `app` |
| `Hash` | texto | SHA-256 da credencial; único. Vira `revogado:<Id>` na revogação |
| `CriadoEm` | data UTC | |
| `UltimoUso` | data UTC, opcional | atualizado na troca por sessão e em cada renovação de sessão do aparelho |
| `RevogadoEm` | data UTC, opcional | |
| `Selo` | texto | HMAC do núcleo sobre `Id`, `UsuarioId`, `Hash`; sem selo válido a linha é ignorada |

Estados: **ativo** → **revogado** (pela tela, por "Sair", pelo limite de 20) ou **vencido** (1 ano sem uso; tratado como revogado na leitura). Não há volta.

## `refresh_tokens` (existente)

- Coluna nova `AparelhoId` (texto, opcional): o aparelho de onde a sessão nasceu. Fica fora do selo. Sessões antigas e de apps sem credencial ficam com `null`.

## Token de acesso

- Claim nova `apr` (id do aparelho), só nas sessões nascidas de um aparelho.
