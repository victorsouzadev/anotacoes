# Research: 042 melhorias do assistente no WhatsApp

## R1. "Lida" e "digitando…"

- **Decision**: assim que a mensagem do dono entra na fila, o plug-in faz `POST /<versao>/<NUMERO_ID>/messages` com
  `{"messaging_product":"whatsapp","status":"read","message_id":"<wamid>","typing_indicator":{"type":"text"}}`.
  - É uma chamada só, que marca como lida e mostra "digitando…".
  - O indicador some quando a resposta chega ou depois de 25 s.
  - A chamada roda antes da IA e não espera retorno para seguir. Uma falha nela só vai para o log como `Warning`, com
    o código.
- **Rationale**: FR-001 e SC-001. É o recurso oficial da Cloud API e não custa mensagem.
- **Alternatives considered**: mandar "Pensando…" como texto, rejeitado porque polui a conversa e conta como mensagem.

## R2. Botões de confirmação

- **Decision**:
  - **Envio**: a confirmação sai como `type: interactive`, com `interactive.type: button`, o texto da 041 ("Vou gravar …
    vale por 10 minutos") e dois botões de resposta. Os ids são `conf:<id da confirmação>:gravar` e
    `conf:<id>:cancelar`, e os títulos, `Gravar` e `Cancelar`.
  - **Recebimento**: no webhook, uma mensagem `type: interactive` com `interactive.button_reply.id` vira uma mensagem
    do dono do tipo `button`, com o texto do título.
  - **Uso**: o `Atendente` só usa a confirmação cujo id está no botão. Botão de confirmação antiga, já cancelada, não
    grava nada (caso de borda da spec).
  - **SIM digitado**: continua valendo para a confirmação aberta.
- **Rationale**: FR-002 e FR-003, com a mesma garantia de uso único da 041 (`UPDATE ... WHERE usada_em IS NULL`).
- **Alternatives considered**: lista (`interactive.type: list`), rejeitada porque dois botões bastam.

## R3. Nova tentativa no envio

- **Decision**:
  - **Quando repetir**: até 2 novas tentativas, com espera de 1 s e depois 3 s, só para falha temporária:
    - HTTP 5xx ou 429;
    - erro de rede ou de prazo;
    - códigos da Meta `1`, `2`, `4`, `80007`, `130429`, `131000` e `131016`.
  - **Quando não repetir**: os outros erros (`131030`, `131047`, `10`, `100`, `190`...) não se repetem.
  - **Prazo do pedido**: 10 s.
  - **Risco de duplicar**: se a Meta aceitou mas a resposta se perdeu no caminho, a nova tentativa pode duplicar a
    mensagem. É aceito, porque é raro e uma resposta repetida custa menos que uma perdida. A regra é testada com uma
    Meta falsa que falha na primeira e aceita na segunda.
- **Rationale**: FR-004 e SC-003.
- **Alternatives considered**: fila persistente de reenvio, rejeitada pelo Princípio VIII. O processo é um só, e a
  retomada da 041 já trata as mensagens recebidas e não respondidas.

## R4. Histórico só com o que foi entregue

- **Decision**: o histórico enviado à IA pega as mensagens recebidas do dono e as enviadas com situação `enviada`,
  `entregue` ou `lida`. As `falhou` ficam de fora.
- **Rationale**: FR-005. O bug real foi três respostas que não chegaram entrarem no contexto como se tivessem chegado.

## R5. Laço de ferramentas nativo

- **Decision**:
  - **Formato**: o `ClienteIa` ganha `Conversar(sistema, mensagens, ferramentas)`. Na OpenRouter, que é o provedor
    configurado, usa o formato OpenAI (`tools` e `tool_calls`); na Anthropic, `tools` e `tool_use`. Os dois provedores
    são configuráveis em `/configuracoes` (Princípio IV).
  - **Nomes**: o nome da ferramenta para a IA é o nome qualificado com `.` trocado por `__` (`cerebro__search`), porque
    os provedores recusam ponto. A volta é por tabela, e não por texto.
  - **Rodadas**: até 3, com até 3 chamadas por rodada.
  - **Conferência**: cada chamada passa por `Permitidas.Le` ou `Permitidas.GravaPermitido` e por
    `Intencao.ConferirArgumentos` da 041. Chamada recusada volta à IA como resultado de erro, sem ser executada.
  - **Gravação**: uma chamada de ferramenta que grava encerra o laço e abre a confirmação com botões. O resumo da
    gravação é montado pelo plug-in com a ferramenta e os argumentos, e não pela IA.
  - **Resultados**: até 8 KB cada, passados pela limpeza de segredos e marcados como dados.
  - **Limite de rodadas**: se a IA ainda pede ferramentas na quarta rodada, a resposta sai com o que já foi lido, mais
    o aviso de possível resposta incompleta.
  - **Volta para o fluxo antigo**: se o provedor responder 400 com erro de ferramentas (modelo sem suporte), o
    `Atendente` volta ao fluxo JSON da 041 nessa mensagem.
- **Rationale**: FR-006 a FR-008 e FR-010, e SC-004 e SC-005. O formato nativo deixa a IA encadear consultas sem um
  protocolo próprio.
- **Alternatives considered**:
  - estender o JSON próprio com várias rodadas, rejeitado porque duplica o que o provedor já faz e erra mais;
  - MCP direto do provedor, rejeitado porque os tokens do hub não podem sair da VPS.

## R6. Resposta direta

- **Decision**: no laço, se a primeira resposta da IA não pede ferramenta, ela é a resposta final. "oi" fica em uma
  chamada só, contra duas na 041.
- **Rationale**: FR-008 e SC-005.

## R7. Teto diário de IA

- **Decision**:
  - **Contagem**: a tabela `whatsapp_uso_ia` guarda o dia (horário de Brasília) e o número de chamadas. O
    incremento é atômico por `INSERT ... ON CONFLICT (dia) DO UPDATE SET chamadas = chamadas + 1 RETURNING chamadas`.
  - **O que conta**: toda chamada à IA, inclusive transcrição e resumo.
  - **Teto**: `WHATSAPP_IA_TETO`, com 200 como padrão.
  - **Passado o teto**: a mensagem é "Atingi o limite de hoje para a IA (N chamadas). Volta à meia-noite. Comandos que
    funcionam: …". No meio de um laço, a resposta sai com o que já foi lido.
- **Rationale**: FR-009 e SC-006.
- **Alternatives considered**: contador em memória, rejeitado porque zera a cada reinício do contêiner.

## R8. Voz

- **Decision**:
  - **Download**: o webhook guarda `audio.id`. O processador faz `GET /<versao>/<media-id>`, que devolve a URL, o
    `mime_type` e o `file_size`, e depois `GET <url>` com o token. Só aceita `audio/ogg` (nota de voz) e `audio/mpeg`
    até 2 MB, cerca de 2 minutos de nota de voz em Opus.
  - **Transcrição**: o áudio vai em base64 ao mesmo provedor, num pedido sem ferramentas, com a instrução de devolver
    só o texto falado. Na OpenRouter, o conteúdo vai como `input_audio`, com `format` deduzido do mime.
  - **Depois**: a transcrição passa pela limpeza de segredos, é gravada no `texto` da mensagem (tipo `audio`) e segue
    como texto. A resposta começa com "🎙️ Entendi: …".
  - **Descarte**: o áudio fica só num `byte[]` local e não vai ao disco nem ao banco.
  - **Falhas**: com a Anthropic configurada, sem suporte a áudio nessa API, ou com erro ou texto vazio, a resposta é
    "Não consegui ouvir o áudio agora; mande por texto."
- **Rationale**: FR-011 e FR-012, e a decisão da sessão de 2026-11-28 (mesmo provedor, sem chave nova).
- **Alternatives considered**: Whisper local, rejeitado pela memória da VPS; serviço dedicado, rejeitado pelo dono.

## R9. `tarefas_criar`

- **Decision**:
  - **Onde**: ferramenta nova no MCP do `hub-tarefas`, num PR próprio daquele repositório.
  - **Argumentos**: `titulo` (texto, obrigatório, até 200 caracteres) e `data` (texto `yyyy-MM-dd`, opcional).
  - **O que faz**: cria a tarefa na lista padrão do usuário do token e devolve o id e o título.
  - **No plug-in**: `tarefas.tarefas_criar` já está em `Permitidas.Gravacao`. A ferramenta aparece no catálogo assim
    que existir, e o resumo da confirmação vira "tarefa \"<título>\" para <data>".
- **Rationale**: FR-013 e T025 da 041.

## R10. Resumo da manhã

- **Decision**:
  - **Ligar e desligar**: os comandos "resumo liga" e "resumo desliga", e "resumo" para consultar, gravam em
    `whatsapp_preferencias` (chave `resumo`).
  - **Horário**: um `BackgroundService` acorda a cada minuto. Às 07:00 de Brasília (até 07:59, para não perder o
    horário depois de um reinício), envia se estiver ligado, sem envio hoje e com a janela aberta (`Janela.AbertaAte`).
  - **Conteúdo**: o laço de ferramentas, com um pedido fixo: tarefas do dia, gastos de ontem e avisos abertos.
  - **Janela fechada**: grava `ultimoMotivo = "janela fechada"` com a data e não tenta de novo nesse dia.
  - **Teto atingido ou IA fora**: sai só o `status` da vigia, porque o texto fixo não precisa de IA.
- **Rationale**: FR-014 e FR-015, e SC-009. Até haver modelo e forma de pagamento, nada sai fora da janela.
- **Alternatives considered**: cron da vigia, rejeitado porque o resumo precisa dos MCPs e da IA, que só o plug-in tem.
