# Spec 046: Canais (painel dos canais no hub)

**Status:** aprovada pelo Victor em 01/12/2026 ("Sim, pode começar"). Entrega 1 em construção.
**Pedido:** "um hub no cérebro que vai ser um dashboard dos canais; inicialmente esse, mas depois vai ter mais canais".
**Respostas do Victor (01/12):** todas as recomendações das 11 perguntas.

## Decisões

| Ponto | Decisão |
|---|---|
| Nome e endereço | **Canais**, id `canais`, rota `/canais`, tabelas `canais_` |
| Tela inicial | Resumo: inscritos, views da semana, vídeos de hoje, metas de monetização. Abas: **Vídeos** e **Calendário** |
| Dados | Entrega 1: dados públicos do YouTube. Entrega 2: Studio (YouTube Analytics), depois que você autorizar a conta. Leituras à mão sempre possíveis |
| Atualização | De hora em hora nas primeiras 48 h de cada vídeo; depois uma vez por dia. Cada leitura fica guardada (histórico e gráficos) |
| Produção | O videofab manda ao hub título, ID, data programada, pilar, duração e lote quando envia um vídeo |
| Canais e plataformas | Tela "Adicionar canal" (nome, plataforma, @). YouTube automático; TikTok e Instagram com números digitados. Canal 3D entra quando existir |
| Ações | Só ver e anotar: leitura semanal, nota por vídeo, próximos passos. **Nada muda no YouTube** |
| Metas | Oficiais de monetização com progresso e previsão, mais metas suas. Destaque quando um vídeo fica bem acima ou abaixo da mediana |
| Acesso | Só você |
| MCP | Sim: ler resumo, vídeos, metas; gravar leituras, notas e passos |
| Visual | Grafite com Dia/Noite, celular primeiro, sem app Android |
| Página do plano (artifact) | Copiar a leitura e os passos marcados; a página fica como arquivo |

## Histórias, em ordem de entrega

### E1. Ver o canal (P1)
Abro `/canais` no celular e vejo, por canal: inscritos, views totais e dos últimos 7 dias, vídeos publicados hoje e
programados, e as barras das metas. Com mais de um canal, um seletor no topo e uma visão "todos".

**Pronto quando:** com o Topete Sabido cadastrado, a tela mostra os números do YouTube de no máximo 1 h atrás.

### E2. Ver cada vídeo (P1)
Aba **Vídeos**: lista com título, data, duração, pilar, views, curtidas, comentários e **views em 48 h**, comparadas
com a **mediana** do canal (acima, na média, abaixo). Tocar abre o vídeo: gráfico de views ao longo do tempo, os
números do Studio quando houver, notas e link para o YouTube.

**Pronto quando:** um vídeo com 48 h mostra o número das 48 h e a comparação com a mediana dos outros.

### E3. Calendário (P2)
Aba **Calendário**: semana atual e próxima, com o que saiu e o que está programado (12h e 19h), marcando dias sem vídeo.

### E4. Cadastrar canais e digitar números (P2)
"Adicionar canal": nome, plataforma (YouTube, TikTok, Instagram), @ e, se quiser, metas próprias. Para plataforma sem
API, um formulário de leitura (data, seguidores, views, curtidas por vídeo).

### E5. Leituras, notas e próximos passos (P2)
Leitura semanal (como a da página do plano), nota em cada vídeo e uma lista de próximos passos marcáveis. A leitura de
30/11 e os passos já marcados vêm da página do plano.

### E6. Metas e previsão (P2)
Metas oficiais do YouTube com progresso: 500 e 1.000 inscritos; 3 mil e 8 mil horas em longos (12 meses); 3, 10 e 20 mi
de views de Shorts (90 dias); a regra nova de 01/02/2027. TikTok: 10 mil seguidores e 100 mil views em 30 dias.
Previsão simples pela média das últimas semanas ("no ritmo atual, chega em ..."), marcada como estimativa.
Metas suas: nome, número, prazo.

### E7. Dados do Studio (P3, depende da sua autorização)
Botão "Ligar o Studio": você entra com a conta do canal e autoriza **só leitura** (`yt-analytics.readonly` e
`youtube.readonly`). Passam a aparecer: views intencionais, "continuaram assistindo", duração média, % assistida,
inscritos ganhos por vídeo, origem do tráfego e os programados/privados. O token fica cifrado no banco
(`Segredos` do SDK), nunca em arquivo nem no chat. Botão "Desligar" apaga o token.

### E8. O videofab avisa o hub (P3)
`publicar --enviar` manda ao hub os dados do vídeo (plataforma, ID, título, programado para, pilar, duração, lote,
projeto). Usa um token `hub_…` criado por você em Configurações → Conexões, guardado só no PC. Sem token, o videofab
segue funcionando como hoje.

### E9. MCP (P2)
Ferramentas: `canais_resumo`, `canais_videos` (com filtro por canal, período, pilar), `canais_video` (detalhe e
histórico), `canais_metas`, `canais_registrar_leitura`, `canais_anotar`, `canais_passos` (listar e marcar).

## Regras

- Só leitura nas plataformas. Nenhum botão publica, apaga ou muda vídeo.
- Os números do Studio só aparecem com a sua autorização; sem ela, o painel diz o que falta.
- Toda previsão aparece como estimativa, com a suposição usada.
- Comparar vídeo com a **mediana do próprio canal**, com vídeos na mesma idade (48 h), como manda o plano.
- Dados por conta: cada linha tem `usuario_id` (`nucleo.users`); só você enxerga.

## Como fica por dentro

- Repositório `hub-canais` a partir do `hub-modelo`, SDK 2.0.0, .NET 9, telas no próprio plug-in com `@grafite/ui`.
- `plugin.json`: `id: canais`, `icone: share` (o hub não tem ícone de gráfico na lista de plug-ins), `mcp: /canais/mcp`, `usaIa: false`, sem `android`, sem `rotasLegadas`.
- Tabelas: `canais_canal`, `canais_video`, `canais_medicao` (uma linha por vídeo e hora/dia), `canais_medicao_canal`,
  `canais_leitura`, `canais_meta`, `canais_nota`, `canais_passo`, `canais_conexao` (token do Studio cifrado).
- Coleta: serviço em segundo plano no próprio container. YouTube Data API v3 (`channels`, `playlistItems`, `videos`):
  cerca de 30 unidades por hora, longe do limite de 10 mil por dia.
- Gráficos seguindo a skill `dataviz` e o Grafite.
- Pool do Postgres: `Maximum Pool Size=3`.

## O que é seu (não faço por você)

1. **Chave da YouTube Data API** (entrega 1): criar no Google Cloud (pode ser o mesmo projeto da credencial OAuth do
   videofab, se já existir) e me dizer quando estiver em `data/plugins/env/canais.env` na VPS, ou me autorizar a
   gravar o arquivo sem ver o valor. Eu nunca leio nem imprimo a chave.
2. **Credencial OAuth "App da Web"** (entrega 2), com o endereço de retorno que eu te passar, e a autorização no botão
   "Ligar o Studio". Atenção: app OAuth em modo "Teste" faz o login vencer a cada 7 dias; para não vencer, o app tem
   de ir para "Em produção" (é você quem decide e aceita a tela do Google).
3. **Token `hub_…`** para o videofab (entrega 3).
4. Aprovar cada passo na VPS (banco, senha, `plugins.lock`) e fazer o merge dos PRs.

## Entregas

| # | O quê | Precisa de você |
|---|---|---|
| 1 | E1, E2, E4, E5, E6, E9 com dados públicos; cópia da página do plano | chave da API; OK na VPS; merges |
| 2 | E7 (Studio) e E3 completo com programados | credencial OAuth e autorização |
| 3 | E8 (videofab avisa o hub) | token `hub_…` |

## Fora do escopo

Publicar, programar ou editar vídeo; API do TikTok ou do Instagram; resumo diário no WhatsApp (pode virar spec
depois); app Android; acesso de outras contas.

## Em aberto

- Ícone: o hub só aceita os ícones da lista `ICONES_DE_PLUGIN`; ficou `share`. Um ícone de gráfico pede mudança no núcleo.
- Coleta: fica no próprio container (BackgroundService), como a sincronização da AUVP no hub-financas.
