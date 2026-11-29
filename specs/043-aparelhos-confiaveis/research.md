# Research: Aparelhos confiáveis

## 1. Credencial separada ou refresh token sem validade?

- **Decision**: credencial de aparelho separada, estável, só para pedir sessão nova. A sessão de hoje continua igual por cima dela.
- **Rationale**: o refresh rotaciona a cada uso e tem detecção de reuso; duas abas ou uma resposta perdida no celular bastam para derrubar a sessão. Uma credencial que não rotaciona não tem essa corrida, e a rotação continua protegendo o token que circula a cada 15 minutos. Apps antigos seguem só com o refresh.
- **Alternatives considered**: refresh de 10 anos (mantém a corrida do reuso, e não dá nome nem lista); cookie HttpOnly (protegeria do JavaScript dos plug-ins, mas não serve aos apps Android e muda a sessão de todas as telas; fica para outra spec).

## 2. Formato e guarda

- **Decision**: 32 bytes aleatórios em base64url, prefixo `apr_`; no banco, SHA-256 em hex e selo HMAC sobre `Id`, `UsuarioId` e `Hash`.
- **Rationale**: mesmo padrão dos refresh tokens e dos tokens MCP (spec 030). Nome, último uso e revogação ficam fora do selo porque mudam; ao revogar, o hash é trocado por `revogado:<id>`, então desfazer a revogação direto no banco não devolve o acesso.

## 3. Como saber qual é o aparelho atual

- **Decision**: o token de acesso da sessão nascida de um aparelho leva a claim `apr` com o id; `refresh_tokens.AparelhoId` carrega o id pelas rotações.
- **Rationale**: a lista marca "este aparelho" e "revogar os outros" sabe quem poupar, sem o cliente mandar a credencial de novo. Plug-ins ignoram a claim.

## 4. Reuso de sessão revogada

- **Decision**: a detecção de reuso só derruba todas as sessões quando o token usado foi **rotacionado** (`ReplacedBy` preenchido). Token revogado por saída ou por revogação de aparelho responde 401 e mais nada.
- **Rationale**: sem isso, um aparelho revogado que tentasse renovar derrubaria as sessões dos apps Android antigos, que não têm credencial para se recuperar.

## 5. Nome inicial

- **Decision**: o cliente pode mandar `nome`; sem ele, o núcleo deduz do User-Agent ("Chrome no Android"). Função pura, sem biblioteca.
- **Rationale**: é só um rótulo que a pessoa pode trocar; uma biblioteca de User-Agent seria dependência nova por pouco.

## 6. Onde ficam os endpoints de gestão

- **Decision**: troca em `/api/auth/aparelho` (sem login, com o limitador `auth`); lista, renomear e revogar em `/api/core/aparelhos` (com login).
- **Rationale**: o interceptor da web não manda `Authorization` para `/api/auth/*`, e o limitador `auth` (20/min por IP) não deve valer para a tela de Configurações. É onde já moram `/api/core/mcp-tokens` e `/api/core/oauth/clientes`.

## 7. Telas dos plug-ins

- **Decision**: `@grafite/ui` (`token-plugin.js`) ganha a mesma recuperação; o "Sair" da barra passa a revogar o aparelho.
- **Rationale**: as telas dos plug-ins renovam a sessão por conta própria; sem isso, quem abrisse direto `/dieta/` depois de 30 dias cairia no login. E um "Sair" que deixasse a credencial no navegador logaria de novo sozinho.
