# Pacotes dos plug-ins (spec 032)

| Pacote | O que é | Onde chega |
|---|---|---|
| `Hub.Plugin.Sdk` (.NET 9) | `plugin.json`, login do núcleo (ES256 pelo JWKS), health, banco compartilhado e segredos | `.nupkg` anexado à Release `sdk-v<versão>` deste repositório (público): os plug-ins baixam sem token |
| `grafite-ui` | `grafite.css` (tokens + componentes `.g-*`), `<grafite-barra>` e `token-plugin.js` | servido pelo hub em `/grafite/` (mesmo domínio dos plug-ins) |

## Plug-in novo

1. "Use this template" no [hub-modelo](https://github.com/victorsouzadev/hub-modelo) (o [hub-exemplo](https://github.com/victorsouzadev/hub-exemplo) é o mesmo esqueleto já com login e banco).
2. `plugin.json`: `id`, `rota` = `/<id>`, `health` sob a rota e `tabelas.prefixo` (ex.: `dieta_`). As regras estão em
   [specs/029-nucleo-plugins/contracts/plugin-manifesto.md](../specs/029-nucleo-plugins/contracts/plugin-manifesto.md)
   e no [plugin.schema.json](plugin.schema.json) (`"$schema": "…/plugin.schema.json"` no editor completa os campos).
3. `sh scripts/baixar-sdk.sh` e `dotnet test`. A CI do plug-in testa, sobe o container e publica `ghcr.io/<dono>/hub-<id>:<commit>`.
4. No núcleo, uma linha no `plugins.lock` (`<id>: ghcr.io/<dono>/hub-<id>@<commit>`) num PR. Depois do deploy, o deployer
   baixa a imagem, confere o manifesto, sobe o container com a conexão do Postgres (`banco/<id>`) e só troca a versão se
   o health responder em 60 s. O papel do plug-in no Postgres não alcança tabela de outro dono.

```csharp
var builder = WebApplication.CreateBuilder(args);
var manifesto = builder.AdicionarPlugin();                       // plugin.json + login do núcleo + porta
builder.Services.AddDbContext<Banco>((sp, o) => o.UsarBancoDoHub(sp.GetRequiredService<OpcoesDoHub>()));
var app = builder.Build();
app.UseAuthentication(); app.UseAuthorization();
app.MapHealthDoPlugin();
app.MapGet(manifesto.Rota + "/api/eu", (HttpContext c) => c.UsuarioId()).RequireAuthorization();
```

```html
<link rel="stylesheet" href="/grafite/grafite.css">
<script type="module" src="/grafite/grafite-barra.js"></script>
<grafite-barra atual="dieta"></grafite-barra>
<script type="module">
  import { fetchDoPlugin } from '/grafite/token-plugin.js';
  const r = await fetchDoPlugin('dieta', 'api/eu');   // troca o login do hub por um token aud=dieta e renova sozinho
</script>
```

## Regras que o SDK garante

- **Login**: só ES256 das chaves do JWKS do núcleo, `aud` = id do plug-in. O token do hub (`aud=notas-vps`) também
  vale enquanto `HUB_ACEITAR_AUDIENCIA_LEGADA` não for `false` (apps Android antigos).
- **Banco** (2.0.0, spec 038): `UsarBancoDoHub` usa o Postgres do `HUB_BANCO` (`Host=...`: banco `hub`, schema e papel
  do id) e recusa qualquer outra coisa. `ReferenciarUsuarios()` mapeia `users` só com o `Id`. Num teste,
  `Dados.TabelasForaDoDono(db.Model, manifesto)` tem de dar vazio.
- **Testes**: `new BancoDeTeste()` cria um banco exclusivo no Postgres de `HUB_PG_TESTE` (na CI, um serviço
  `postgres:17-alpine`; sem a variável, `localhost:5432` com a senha `teste`) e apaga no `Dispose`. `Criar()` devolve a
  conexão para o `HUB_BANCO`.
- **Esquema**: sem migrações. Ao subir, `Esquema.Garantir(db)` cria as tabelas, os índices e as colunas novas do modelo
  (com trava para dois processos subindo juntos); não apaga nem troca tipo.
- **MCP**: `app.MapMcp(manifesto.Mcp!).ExigirMcpDoPlugin()` aceita o OAuth do núcleo (`aud=<id>`, `jti` revogado para
  em até 60 s) e os tokens `hub_…` de Configurações → Conexões; o login do hub (`aud=notas-vps`) não abre o MCP. Sem
  login, o 401 traz o `resource_metadata` que o Claude usa para descobrir o OAuth.
- **IA**: com `usaIa: true` no manifesto, `IaDoHub.ObterConfiguracao(httpContext)` devolve provedor, modelo e chave
  de IA do usuário da requisição (guardados no núcleo, 10 min em memória).
- **Segredos**: `Segredos.DoAmbiente()` cifra com AES-GCM e a `SEGREDO_PLUGIN` do plug-in.

## Variáveis que o deployer passa

`HUB_PLUGIN_ID`, `HUB_BANCO`, `HUB_JWKS`, `HUB_NUCLEO`, `HUB_SEGREDO_SERVICO` (chamadas a `/api/core/*`, como
`/api/core/revogados`) e `VERSAO`. Nunca `JWT_SECRET` nem `data/core`.

## Versões

Mudar `<Version>` no `Hub.Plugin.Sdk.csproj` publica uma Release nova (`.github/workflows/pacotes.yml`). O deployer aceita
o contrato atual e o anterior (`Plugins.ContratoAtual`).

- 2.0.0 (spec 038, T019): sem SQLite. Saem `MigracaoDeBase`, `BaseDoPlugin.MigrarComBase`, `Dados.RetentativaDoHub` e
  `Dados.Ocupado`; `HUB_BANCO` sem `Host=` derruba a subida com a mensagem do motivo. Entra `BancoDeTeste`.
- 1.8.0 (spec 041): `IaDoHub.ObterConfiguracao(token, usuario)`, para quem recebe o token do usuário fora da requisição
  (o plug-in whatsapp, com a sessão curta do núcleo).
