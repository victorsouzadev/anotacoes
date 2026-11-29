# Implementation Plan: Aparelhos confiáveis

**Branch**: sem branch própria (branch da sessão) | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/043-aparelhos-confiaveis/spec.md`

## Summary

Cada aparelho passa a guardar uma credencial própria, opaca e sem validade de calendário, emitida no login. Quando a sessão de hoje (acesso de 15 min + renovação de 30 dias) cai, o cliente troca a credencial por uma sessão nova em `POST /api/auth/aparelho`, sem senha. O núcleo guarda só o hash, com selo, na tabela nova `core_aparelhos`; a tela de Configurações lista, renomeia e revoga. A sessão e os tokens que os plug-ins validam não mudam.

## Technical Context

**Language/Version**: C# / .NET 9 (núcleo), TypeScript / Angular 21 (web), JavaScript puro (`@grafite/ui`)

**Primary Dependencies**: as que já existem (EF Core + Npgsql/SQLite, `TokenService`, `Selo`, limitador `auth`); nenhuma nova

**Storage**: Postgres `hub`, schema `nucleo` (SQLite nos testes). Tabela nova `core_aparelhos` e coluna nova `refresh_tokens.AparelhoId`, criadas pelo `EsquemaNucleo` (spec 037)

**Testing**: xUnit em `Notas.Api.Tests` (integração pelo `TasksApiFactory`), Vitest no `frontend` e em `pacotes/grafite-ui`

**Target Platform**: VPS Linux (Docker Compose); navegadores no celular e no computador; apps Android pelo contrato

**Project Type**: web (backend + frontend) e pacote compartilhado das telas dos plug-ins

**Performance Goals**: a troca por aparelho custa uma leitura por hash e duas gravações, como a renovação de hoje

**Constraints**: apps Android já instalados não podem quebrar (resposta do login igual quando o cliente não pede aparelho); plug-ins não mudam; sem dependência nova

**Scale/Scope**: uso pessoal, até 20 aparelhos por conta

## Constitution Check

- **I. Um hub, um login, um banco**: só o núcleo emite e confere a credencial; plug-ins seguem validando por JWKS. Tabela nova no schema `nucleo`, prefixo `core_`. OK.
- **II. Dados sagrados**: mudança só aditiva (tabela e coluna novas). Toda consulta de aparelho filtra pelo dono. A credencial fica só como hash e aparece uma vez, na resposta do login; nunca em log. OK.
- **III. Local-first**: sem rede, a web não derruba o aparelho autorizado (só um 401 da troca descarta a credencial). OK.
- **IV. IA**: não se aplica.
- **V. Lógica pura com testes**: nome do aparelho pelo User-Agent em função pura com teste; contrato novo com teste de integração; `@grafite/ui` com teste. OK.
- **VI. Grafite**: a seção nova usa os componentes da tela de Configurações. OK.

Sem violações; reavaliado depois do desenho, sem mudança.

## Project Structure

### Documentation (this feature)

```text
specs/043-aparelhos-confiaveis/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/api.md
└── tasks.md
```

### Source Code (repository root)

```text
backend/Notas.Api/
├── Services/Auth/Aparelhos.cs          # novo: entidade, serviço e NomeDeAparelho (puro)
├── Endpoints/AparelhosEndpoints.cs     # novo: /api/auth/aparelho e /api/core/aparelhos
├── Endpoints/AuthEndpoints.cs          # login/registro/refresh/logout
├── Auth/Selo.cs                        # selo da linha de aparelho
├── Data/AppDbContext.cs                # core_aparelhos, RefreshToken.AparelhoId
├── Dtos/Dtos.cs
└── NotasApp.cs
backend/Notas.Api.Tests/AparelhosTests.cs

frontend/src/app/
├── core/auth.service.ts (+ spec), auth.guard.ts, aparelhos.service.ts
└── features/configuracoes/configuracoes.page.{ts,html}

pacotes/grafite-ui/
├── token-plugin.js, grafite-barra.js, grafite-ui.test.js, package.json
```

**Structure Decision**: tudo no núcleo e no `@grafite/ui`, que o hub serve em `/grafite/` para as telas dos plug-ins. Nenhum plug-in muda.

## Complexity Tracking

Sem violações a justificar.
