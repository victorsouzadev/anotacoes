# Contrato da API: aparelhos confiáveis

Tudo em JSON. Erros no formato de sempre: `{ "error": "..." }`.

## Entrar e criar conta (mudança aditiva)

`POST /api/auth/login` e `POST /api/auth/register`

Pedido: os campos de hoje mais `aparelho`, opcional.

```json
{ "email": "a@b.c", "password": "...", "aparelho": { "tipo": "app", "nome": "Tarefas no Pixel 8" } }
```

- `tipo`: `navegador` (padrão) ou `app`. `nome`: opcional, até 60 caracteres; sem ele o núcleo deduz do `User-Agent`.
- Sem `aparelho`, a resposta é **idêntica à de hoje** (apps já instalados).

Resposta com `aparelho`: a de hoje mais dois campos.

```json
{ "accessToken": "...", "refreshToken": "...", "user": { "id": "...", "email": "..." },
  "deviceToken": "apr_...", "aparelho": { "id": "...", "nome": "Tarefas no Pixel 8", "tipo": "app" } }
```

`deviceToken` aparece só aqui. O cliente guarda junto com a sessão.

## Refazer a sessão sem senha

`POST /api/auth/aparelho` (sem `Authorization`; limite de 20/min por IP)

```json
{ "deviceToken": "apr_..." }
```

- `200`: `{ accessToken, refreshToken, user }`, como o `/refresh`. A credencial continua a mesma.
- `401` `Aparelho não autorizado.`: credencial desconhecida, revogada ou vencida. O cliente descarta a credencial e pede senha.

Uso esperado no cliente: tentar `/api/auth/refresh`; se der 401 (ou não houver refresh), tentar `/api/auth/aparelho`; só depois ir para o login. Falha de rede não descarta a credencial.

## Sair

`POST /api/auth/logout` — `{ "refreshToken": "...", "deviceToken": "apr_..." }` (os dois opcionais). Revoga a sessão e o aparelho. `204` sempre.

## Gerenciar (com `Authorization: Bearer <token do hub>`)

| Método e rota | Corpo | Resposta |
|---|---|---|
| `GET /api/core/aparelhos` | | `200` `[{ id, nome, tipo, criadoEm, ultimoUso, atual }]`, o atual primeiro |
| `PATCH /api/core/aparelhos/{id}` | `{ "nome": "..." }` | `204`; `400` nome vazio ou longo; `404` não é seu |
| `DELETE /api/core/aparelhos/{id}` | | `204`; `404` não é seu |
| `POST /api/core/aparelhos/revogar-outros` | | `200` `{ "revogados": n }` |

- `atual` vem da claim `apr` do token. Numa sessão sem aparelho (app antigo), nenhum é o atual e "revogar outros" revoga todos.
- Revogar encerra as sessões nascidas do aparelho; o token de acesso em uso vale até vencer (15 min no máximo).

## Token de acesso

Sessões nascidas de um aparelho levam a claim `apr`. Plug-ins não precisam olhar para ela.
