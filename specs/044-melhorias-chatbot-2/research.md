# Research: 044 melhorias do assistente no WhatsApp

Conferido no código dos plug-ins em 2026-11-29.

## R1. Onde mora o horário do lembrete
- **Decision**: campo novo `LembreteMinuto` (inteiro, 0–1439, nulo) em `tasks_items`. O lembrete sai em
  `DueDate` (dia em Brasília) + `LembreteMinuto`.
- **Rationale**:
  - a tarefa é a fonte (FR-002);
  - se a data muda pela tela ou pelo app, o lembrete acompanha;
  - o `PUT` de sincronização grava só os campos que recebe, então o app Android, que não conhece o campo, não o apaga.
- **Alternatives**:
  - horário absoluto (`LembreteEm`) ficaria velho quando a data mudasse;
  - tabela de lembretes no WhatsApp criaria uma segunda fonte.

## R2. Como os avisos não se repetem nem se perdem
- **Decision**: tabela `whatsapp_avisos` com `Chave` única. As chaves:
  - lembrete: `lembrete:<tarefa>:<data>:<minuto>`;
  - tarefas do dia: `dia:<data>`;
  - orçamento: `orcamento:<categoria>:<ano-mes>:<80|100>`;
  - teto de IA: `teto:<data>`.
- O serviço de fundo, a cada minuto: gera o que venceu, aplica a regra pura (silêncio, janela, agrupamento) e só depois
  envia. A linha é marcada antes do envio, como no resumo da manhã.
- O envio fica preso a uma regra de tempo: um lembrete com mais de 12 h de atraso vai para o resumo da manhã.
- **Rationale**: o reinício no meio não manda duas vezes (FR-003), e a chave aguenta duas leituras do mesmo minuto.

## R3. Fora da janela de 24 h
- **Decision**: o modelo de Utilidade `aviso_hub` (configurável em `WHATSAPP_MODELO_AVISO`), com um parâmetro de hora:
  "Você tem um aviso do hub às {{1}}. Responda esta mensagem para ver."
  - A Meta aceitou → o aviso fica `aguardando-resposta`, e o texto sai quando o dono escrever.
  - Sem modelo, ou com recusa por pagamento ou modelo (132001, 131042, 131047 e afins) → fica `aguardando-janela`, e
    sai na próxima mensagem do dono, junto com a resposta.
- **Rationale**: na 041, a Meta classificou como Marketing um modelo com texto livre. Só a hora como variável mantém
  Utilidade. O pagamento é com o dono.
- **Alternatives**: mandar o texto no modelo (vira Marketing e custa mais); descartar o aviso (viola o SC-005).

## R4. Escrita nas Finanças
- **Decision**: duas ferramentas MCP de gravação no `hub-financas`.
  - `financas_lancar(valor, descricao, categoria, data, estabelecimento?)`:
    - cria uma `Transacao` de despesa;
    - `OrigemExterna = "whatsapp"` e `IdExterno` igual ao id da confirmação, para não gravar duas vezes;
    - `Status` confirmado;
    - só reais;
    - a categoria é o enum que já existe.
  - `financas_desfazer_lancamento(id)`:
    - apaga o lançamento só se ele for do usuário do token, de origem `whatsapp` e criado há até 10 min;
    - devolve o que apagou.
- A leitura `financas_orcamento_mes(ano, mes)` devolve, por categoria, o orçado (percentual × total), o gasto e o
  percentual.
- No WhatsApp, `financas` deixa de ser "plug-in só de leitura": as ferramentas com `ReadOnly = false` no MCP não entram
  como leitura, e só as duas de cima entram na lista de gravação.
- **Rationale**: o `IdExterno` com o índice único que já existe impede o lançamento duplo pelo mesmo botão. O limite de
  10 minutos fica no plug-in dono dos dados, e não só no WhatsApp.

## R5. Foto e PDF na IA
- **Decision**:
  - foto e documento chegam com o id da mídia, como o áudio da 042;
  - o plug-in baixa a mídia e manda a imagem ao provedor como `image_url` em base64 (OpenRouter) ou `image`
    (Anthropic). O PDF vai como `file` (OpenRouter) ou `document` (Anthropic);
  - a instrução diz que é foto de comprovante ou arquivo;
  - a mídia não é guardada no plug-in;
  - a leitura conta uma chamada no teto;
  - provedor sem suporte → "não consegui ler a imagem; mande o valor por texto".
- **Rationale**: o mesmo caminho do áudio, sem modelo local na VPS.

## R6. Arquivo no Cérebro
- **Decision**:
  - ferramenta `capture_file(file_name, mime, content_base64, note?)` no MCP do Cérebro, até 10 MB, que chama o mesmo
    serviço do `POST /captures/file`. Ele já guarda o anexo e tira o texto pelo `AttachmentReader`;
  - na confirmação, o WhatsApp guarda só o id da mídia da Meta;
  - no toque em *Gravar*, baixa de novo e chama `capture_file`.
- **Rationale**:
  - o argumento da confirmação fica pequeno;
  - a mídia da Meta vale por 30 dias, bem mais que os 10 min da confirmação.

## R7. Lista interativa e citação
- **Decision**:
  - a ferramenta local `whatsapp.escolher(pergunta, opcoes[{id,titulo,descricao?}])`, de 2 a 10 opções, manda uma
    `interactive` do tipo `list` e encerra a rodada;
  - o `list_reply` volta como mensagem do dono "Escolhi: <título> (id <id>)", que a IA usa no passo seguinte;
  - a citação: `context.id` no webhook vai para `Mensagem.Citada`;
  - no histórico, entra "O dono respondeu citando: <texto da mensagem citada>".
- **Rationale**: a escolha continua com a IA, e o plug-in só desenha a lista.

## R8. Medidas
- **Decision**: colunas novas na mensagem enviada:
  - `RespondeA` (id da recebida);
  - `DuracaoMs`;
  - `ForaDaJanela`;
  - `ErroCodigo`, gravado também quando o status `failed` chega depois.

  No uso de IA entram `Tokens` e `CustoUsd`. O custo vem do `usage.cost` do OpenRouter. Sem ele, vem de tokens × preço
  configurado (`WHATSAPP_IA_PRECO_MILHAO`, em dólares). O câmbio fica em `WHATSAPP_DOLAR` (padrão 5,50).
- O p95 é calculado em memória sobre as durações do período (no máximo alguns milhares de linhas).
- **Rationale**: tudo já passa pelo plug-in; não precisa de tabela de métricas à parte.

## R9. Teste diário
- **Decision**:
  - a vigia, às 4h10, faz o `POST` no webhook pelo Caddy (`https://<host>/whatsapp/webhook`), assinado com o segredo
    do app;
  - a mensagem vem do número do dono, com id `teste-e2e-<data>` e texto `ping-teste`;
  - o plug-in reconhece o prefixo: grava e processa como sempre, mas o `Atendente` responde "pong" sem IA, e o envio vai
    para `/data/db/whatsapp-teste.json` (`{id, ok, etapa, em}`) em vez da Meta;
  - as linhas do teste são apagadas no fim;
  - a vigia lê o arquivo depois de 60 s. Sem `ok` para o id do dia, abre o incidente `whatsapp:teste`, e fecha quando
    um teste passar.
- **Rationale**: prova a assinatura, o filtro, o banco, a fila e o processador, sem custo e sem mandar nada à Meta.
  O segredo do app já está no ambiente da vigia (`WHATSAPP_SEGREDO_APP` vai no `.env` do whatsapp; a vigia lê o mesmo
  arquivo).
- **Alternatives**: chamar o health (não passa pelo webhook); mandar uma mensagem de verdade (custo e barulho).
