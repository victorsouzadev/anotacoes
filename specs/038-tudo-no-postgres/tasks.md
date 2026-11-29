# Tasks: Núcleo e plug-ins no Postgres

## Fase 1: SDK
- [x] T001 `Esquema.Garantir` em `pacotes/Hub.Plugin.Sdk`, para SQLite e Postgres, com os testes de `EsquemaNucleoTests` nos dois
- [x] T002 Escolha do provedor pelo `ConnectionStrings:Db` (`Host=` liga o Npgsql) e publicação de uma versão nova do SDK

## Fase 2: Núcleo
- [x] T003 Núcleo com Npgsql e `Esquema.Garantir` do SDK; `EsquemaNucleo` sai
- [x] T004 Testes do backend contra Postgres na CI (serviço `postgres:17-alpine`), também em modo invariante. A `SitesTests` (Publicar) tem fábrica própria e segue no SQLite; vai para o Postgres na T019
- [x] T005 Busca sem diferenciar maiúsculas e minúsculas e datas em UTC revisadas no núcleo: e-mail com colação ICU `ci` no Postgres; selos de `refresh_tokens` e `core_oauth_tokens` aceitam a data em microssegundos; SQL cru da recifragem com colunas entre aspas

## Fase 3: Plug-ins (um PR por repositório)
- [x] T006 hub-notas (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T007 hub-financas (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T008 hub-tarefas (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T009 hub-dieta (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T010 hub-treino (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T011 hub-criativo (SDK 1.5.1 e `Esquema.Garantir`)
- [x] T012 hub-cerebro (o `HubDb` aceita `HUB_BANCO` no formato Postgres; a migração 033 só roda no SQLite)

## Fase 4: Cópia
- [x] T013 `ferramentas/CopiaParaPostgres` com conversão de tipos e conferência de contagens. Papéis e permissões em `scripts/postgres-hub.sh`
- [x] T014 Ensaio com uma cópia do `notas.db` de produção (backup de 22/11) num Postgres local; a cópia foi apagada no fim. Núcleo e plug-ins criaram os schemas, a cópia conferiu 52 tabelas em cerca de 1 s, e somas e contagens de 415 colunas bateram com o SQLite (só `core_plugins_estado` mudou, reescrita pelo núcleo do ensaio). As permissões entre papéis recusaram o que deviam

## Fase 5: Backup
- [x] T015 `pg_dump` do banco `hub` em `scripts/backup.sh` e na cópia externa (036, que já leva a pasta de backups inteira)

## Fase 6: Janela na VPS (precisa de confirmação)
- [x] T016 Criar o banco `hub`, os schemas e os papéis, e gravar as senhas nos `.env`. O papel do núcleo precisa de `SELECT` em `financas.configuracoes_auvp` e de `financas` no `search_path` (recifragem). Feito em 22/11: senhas em `/root/.config/notas-pg.env` (600), conexões em `data/plugins/banco/<id>` e `HUB_BANCO_NUCLEO` no `.env`
- [x] T017 Parar o hub, copiar, conferir, trocar as conexões e subir; se a conferência falhar, voltar para o SQLite. Feito em 22/11: 52 tabelas e 5498 linhas, 415 colunas conferidas sem diferença; o `notas.db` ficou intacto (backup `notas-20261122-1436.db`)
- [x] T018 Conferir cada ferramenta e as permissões entre papéis. Núcleo e os oito plug-ins com health ok; plug-in não lê `users` nem o schema de outro, e o núcleo lê a chave do AUVP

## Fase 7: Limpeza
- [x] T019 Tirar o SQLite do código do núcleo, do SDK e dos plug-ins — 2026-11-29: o núcleo só aceita a conexão do Postgres (os testes, inclusive os do Publicar, criam um banco por fábrica com o `BancoDeTeste` do SDK); o SDK 2.0.0 recusa `HUB_BANCO` sem `Host=` e perdeu `MigrarComBase`, a retentativa e o contador do SQLite; o deployer não copia nem retrata mais o `notas.db` e sobe sem `HUB_BANCO` o plug-in sem `banco/<id>` (a Anotação, que só usa arquivos); cada plug-in foi para o SDK 2.0.0 com os testes no Postgres, um PR por repositório. Ficam com SQLite, de propósito: o backup dos apps publicados (o banco é do app) e a `ferramentas/CopiaParaPostgres`, que serve de modelo para trazer apps de fora
- [x] T020 Documentação: README, DEPLOY, constituição, specs 031 e 037 (a remoção do SQLite entra junto com a T019)

## Decisões de 2026-11-28

- **T019 liberada**: o dono aceitou perder a volta para o SQLite. O `notas.db` não muda desde 2026-11-22 (60 tabelas,
  4,8 MB) e segue nos backups. Antes de tirar o código, a última cópia do `notas.db` fica no backup externo. O SQLite
  dos sites do Publicar (`app.db` de cada site) fica: é recurso da ferramenta, não a volta.
- **Anotação continua em arquivos** (`documents.jsonl`, `claude_proposals.jsonl` e `manual_review.jsonl` em
  `data/plugins/dados/anotacao`), sem schema no Postgres.
- **Sobras apagadas na VPS**: `data/anotacao` (cópia idêntica da pasta do plug-in) e `ANOTACAO_USUARIOS` do `.env` do
  núcleo (o plug-in usa `Anotacao__Usuarios` no próprio `.env`). O `.env` anterior ficou em `.env.bak-20261128`.
