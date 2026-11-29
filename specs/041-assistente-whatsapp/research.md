# Research: 041 assistente no WhatsApp e avisos do servidor

## R1. Onde roda a vigia
- **Decision**: script Python 3 (biblioteca padrão) `scripts/vigia.py` no cron do root, a cada 5 minutos, com `fcntl.flock` contra sobreposição.
  - Linha do cron: `*/5 * * * * [ -x /opt/notas-vps/scripts/vigia.py ] && /opt/notas-vps/scripts/vigia.py >> /var/log/notas-vigia.log 2>&1`.
  - Entra no `logrotate-notas-limpeza`.
- **Rationale**: FR-005 pede que a vigia avise com o hub, o Postgres ou o próprio Docker fora do ar. O cron já é o caminho
  da limpeza, dos tetos e do backup, e entre uma conferência e outra não ocupa memória (FR-021).
- **Alternatives**:
  - Um serviço `BackgroundService` no núcleo ou no plug-in cai junto com o hub.
  - Um contêiner próprio gasta de 30 a 80 MB o tempo todo e para se o Docker parar.
  - Um timer do systemd seria equivalente, mas foge do padrão dos outros scripts.

## R2. O que a vigia confere e com que limite
- **Decision**: um problema por alvo, cada um com uma chave estável (por exemplo `conteiner:viihmimos-web-1`).
  - **`hub`**: `GET https://cerebro.vsitefy.com.br/api/health` (`VIGIA_HUB_URL`) falha ou demora mais de 10 s. Passa pelo Caddy, então pega também o proxy.
  - **`conteiner:<nome>`**: `State.Status` é `restarting`; ou `State.Health.Status` é `unhealthy`; ou `State.Status` é
    `exited` com `RestartPolicy.Name` diferente de `no`. Vale para qualquer contêiner, do hub ou de fora.
  - **`disco`**: `/` acima de 85% (`VIGIA_DISCO_MAX`).
  - **`memoria`**: `MemAvailable` abaixo de 150 MB (`VIGIA_MEMORIA_MIN_MB`), ou swap com menos de 10% livre e `MemAvailable`
    abaixo de 300 MB (2× o mínimo). Na primeira conferência na VPS (2026-11-28) o swap estava 100% cheio de páginas paradas,
    com 486 MB disponíveis e sem troca; sozinho, isso viraria um incidente permanente.
  - **`backup`**: `data/db/backup-status.json` com `concluidoEm` mais velho que 36 h, ou ausente.
  - **`backup-externo`**: `data/db/backup-externo.json` com uma `falha` mais nova que o último `concluidoEm`.
- **Rationale**: atende FR-001 e os três casos reais da spec: o hub fora do ar no build, o `viihmimos-web` "unhealthy" e a
  cópia externa de 26/11. Os arquivos do backup já existem e o núcleo já os lê (`SistemaOptions`).
- **Alternatives**: ler o `/api/plugins` do núcleo, que não funciona com o núcleo fora do ar.

## R3. Estados, avisos e repetição
- **Decision**: máquina de estados por chave, guardada no `vigia.json`.
  - `suspeito` (visto uma vez) → `aberto` (duas seguidas: aviso de começo) → `recuperando` (sumiu uma vez) → `fechado`
    (sumiu duas: aviso de fim, com a duração).
  - Lembrete quando `agora - ultimoAviso >= 24 h`.
  - Tudo o que abre ou fecha na mesma conferência sai numa mensagem só (FR-004).
  - Teto de 20 envios por 24 h, contados numa lista de horários: acima dele, o texto vai para `resumoAcumulado`, que sai
    numa mensagem quando o primeiro horário da lista completa 24 h.
  - Envio que falha fica em `pendentes` e é tentado na conferência seguinte, sem gerar outro (FR-006). Um pendente com
    mais de 24 h é juntado ao próximo.
  - Incidentes fechados ficam 30 dias no arquivo.
- **Rationale**: FR-002, FR-003, FR-006, FR-008, SC-002 e SC-003. Cada transição é uma função pura, testável com entradas
  fixas.

## R4. Envio pela Meta (texto livre ou modelo)
- **Decision**: `POST https://graph.facebook.com/<WHATSAPP_GRAPH_VERSAO>/<WHATSAPP_NUMERO_ID>/messages`.
  - A versão padrão é `v23.0`, configurável.
  - O token vai só no cabeçalho do `urllib`, sem processo filho, então não aparece no `ps`.
  - **Janela aberta**: se `whatsapp-janela.json` diz que a última mensagem do dono foi há menos de 23 h 50 min, sai como
    `type: text`, com o texto completo.
  - **Sem janela**: sai pelo modelo `WHATSAPP_MODELO` (`aviso_servidor`, `pt_BR`), com um parâmetro de corpo: a hora
    local do aviso (`28/11 14:05`).
  - O texto do modelo é: "Alerta do seu servidor: um problema foi detectado em {{1}}. Responda detalhes para ver o que
    aconteceu." Foi enviado à Meta como Utilidade em 2026-11-28. A primeira proposta tinha o resumo do aviso na variável
    ("Aviso do servidor do hub: {{1}}. ..."), e a Meta avisou que rejeitaria como Utilidade e recomendou Marketing; com
    texto livre na variável, o conteúdo pode ser qualquer coisa. Responder "detalhes" abre a janela de 24 h, e o resto
    sai como texto livre.
  - Os erros `132000` a `132015` (modelo ausente, não aprovado ou com parâmetro errado) e `190` (token inválido) ficam
    em `conta.ultimoErro` do `vigia.json`, sem o corpo da resposta. A tela do plug-in mostra esse erro (FR-020).
- **Rationale**: FR-007 e SC-007. O token só tem `whatsapp_business_messaging`, então não dá para consultar o estado do
  modelo; o erro de envio é a fonte. A margem de 10 minutos evita mandar texto livre no limite da janela.
- **Alternatives**: mandar sempre pelo modelo, que é mais simples, mas o texto é pobre e cada aviso custa R$ 0,035.

## R5. Onde ficam os segredos e a configuração
- **Decision**: `data/plugins/env/whatsapp.env` é a fonte única, lida pelo plug-in (`--env-file` do deployer) e pela
  vigia, que lê as linhas `NOME=valor` sem executar nada.
  - Variáveis: `WHATSAPP_TOKEN`, `WHATSAPP_NUMERO_ID`, `WHATSAPP_DESTINO`, `WHATSAPP_MODELO`, `WHATSAPP_GRAPH_VERSAO`,
    `WHATSAPP_SEGREDO_APP` (App Secret, para a assinatura) e `WHATSAPP_VERIFICACAO` (token de verificação do webhook,
    `openssl rand -hex 32`).
  - Passam do `.env` do núcleo para esse arquivo: `WHATSAPP_NUMERO_ID`, `WHATSAPP_DESTINO` e `WHATSAPP_MODELO`. O
    `WHATSAPP_TOKEN`, que o dono ainda não colou, já vai direto para lá.
  - No núcleo fica só `HUB_WHATSAPP_DONO=<e-mail>`, que diz em nome de quem a rota de sessão emite tokens.
- **Rationale**: Princípio II e FR-017. Um arquivo só evita dois tokens divergentes. O `--env-file` do deployer já é o
  canal dos segredos de plug-in (o `agente.env`).
- **Alternatives**: deixar tudo no `.env` do núcleo, que o plug-in não recebe.

## R6. Como o plug-in fala em nome do dono
- **Decision**: `POST /api/core/whatsapp/sessao` no núcleo.
  - Só aceita o segredo de serviço do plug-in `whatsapp` (`PluginDoServico`).
  - Devolve tokens ES256 de 5 minutos para o usuário de `HUB_WHATSAPP_DONO`, um por audiência de uma lista fixa no
    código: `whatsapp`, `financas`, `tarefas` e `cerebro`.
  - Sem `HUB_WHATSAPP_DONO` ou sem esse usuário, devolve 404 e a conversa diz que não está configurada.
  - O plug-in guarda os tokens na memória até 30 s antes de vencerem.
  - O SDK 1.8.0 ganha `IaDoHub.ObterConfiguracao(string token, string usuario)`, para usar o token `aud=whatsapp` em
    `/api/core/ia`. O manifesto declara `usaIa: true`.
- **Rationale**:
  - Os MCPs dos plug-ins já aceitam o JWT do núcleo com `aud=<id>` (`McpDoPlugin.Permite`).
  - O plug-in não escolhe o usuário nem a audiência, então um plug-in comprometido não ganha acesso a outra conta nem à
    Anotação.
  - Os tokens são curtos, e o `jti` entra na revogação de sempre.
- **Alternatives**: token MCP estático (ver Complexity Tracking do plano); o núcleo fazer a conversa ele mesmo, o que
  traria a ferramenta de volta para o núcleo, contra a spec 035.

## R7. Como a IA usa as ferramentas
- **Decision**: duas chamadas de texto, sem a função de ferramentas do provedor.
  1. **Intenção**: o prompt leva as últimas 10 mensagens, a lista fechada de ferramentas (nome, descrição e argumentos,
     tirados do `tools/list` de cada MCP e filtrados pela lista permitida) e pede um JSON:
     `{"acao":"ler","chamadas":[...até 3]}`, `{"acao":"gravar",...}`, `{"acao":"recusar","motivo":...}` ou
     `{"acao":"responder","texto":...}`.
  2. **Execução**: o plug-in confere o JSON (`Intencao.Validar`, com ferramenta na lista e argumentos do tipo certo) e
     chama os MCPs.
  3. **Resposta**: a IA recebe os resultados e escreve a resposta, com até 1.500 caracteres e formato de WhatsApp.
  - Intenção inválida dá uma segunda tentativa; se falhar de novo, o dono recebe "não entendi, tente `ajuda`".
  - O provedor é o que o dono configurou (`anthropic` ou `openrouter`), chamado por um `ClienteIa` mínimo, como o do
    `hub-cerebro`.
- **Rationale**:
  - Princípio IV: a resposta da IA é conferida antes de virar ação.
  - O mesmo código serve aos dois provedores.
  - Com no máximo 3 chamadas, o tempo fica dentro dos 30 s (SC-004).
- **Alternatives**: a função de ferramentas de cada provedor (dois formatos, laço aberto); o Claude Code como no
  `hub-agente` (Node, um processo por mensagem, lento e pesado para 256 MB).

## R8. Webhook da Meta
- **Decision**:
  - **`GET /whatsapp/webhook`**: confere `hub.mode=subscribe` e `hub.verify_token == WHATSAPP_VERIFICACAO`, comparados
    em tempo constante, e devolve `hub.challenge`.
  - **`POST /whatsapp/webhook`**: lê o corpo cru (até 256 KB) e confere `X-Hub-Signature-256` (HMAC-SHA256 com
    `WHATSAPP_SEGREDO_APP`, comparação em tempo constante). Assinatura errada recebe 401 e só um contador.
  - Com a assinatura certa, o plug-in grava cada `messages[]` com `id` único (`meta_id`); a repetida é ignorada
    (FR-011). Depois põe a mensagem numa `Channel` e responde 200.
  - `statuses[]` (entregue, lido, falhou) só atualiza a mensagem enviada.
  - Na subida, as mensagens `recebida` com menos de 10 minutos voltam para a fila.
  - Limite de 120 chamadas por minuto na rota, pelo `RateLimiter` do ASP.NET.
- **Rationale**: FR-009, FR-010 e FR-011. A Meta reenvia quando não recebe 200 rápido, então o trabalho é assíncrono.
- **Alternatives**: processar dentro do POST, o que geraria reenvio da Meta com a IA lenta.

## R9. Número do dono e outros números
- **Decision**:
  - O `from` é comparado com `WHATSAPP_DESTINO`, só com os dígitos.
  - Outro número não recebe resposta. A mensagem fica gravada com o número mascarado (`+55 94 9****-5571`) e sem o
    texto (FR-010, SC-005).
  - Foto, áudio e documento recebem "por enquanto eu só entendo texto".
- **Rationale**: o registro mostra que houve a tentativa sem guardar dado de terceiro.

## R10. Confirmação "SIM"
- **Decision**:
  - Uma confirmação aberta por vez, na tabela `whatsapp_confirmacoes`, com `expira_em = criada + 10 min`.
  - O `SIM` (sem diferença de maiúscula e acento, também "sim." ou "s") marca `usada_em` numa transação com
    `UPDATE ... WHERE usada_em IS NULL AND expira_em > now()`. Só quem atualiza uma linha executa (FR-014, SC-006).
  - Qualquer outra mensagem com uma confirmação aberta a cancela e responde "cancelei".
  - Gravações permitidas: `cerebro.capture` (nota na Inbox) e `tarefas.tarefas_criar` (ferramenta nova no
    `hub-tarefas`).
  - Apagar, servidor, configuração e pagamento estão numa lista de recusa, e nunca existe ferramenta para eles
    (FR-015).
- **Rationale**: idempotência pelo banco, sem trava em memória.

## R11. Histórico e limpeza
- **Decision**:
  - `whatsapp_mensagens` guarda texto e hora por 30 dias (FR-018). Um `BackgroundService` apaga as linhas mais velhas a
    cada 6 h, e as confirmações vencidas há mais de 1 dia.
  - A tela mostra as 50 últimas mensagens.
  - Antes de gravar e antes de mandar à IA, passa a mesma limpeza de segredos do `hub-agente`: padrões `Bearer `,
    `EAA[A-Za-z0-9]{20,}` (token da Meta), `sk-`, `ghp_`, `github_pat_`, `Password=` (FR-017, SC-008).
- **Rationale**: FR-017 e FR-018.

## R12. Memória
- **Decision**:
  - O plug-in roda com GC de estação (padrão do deployer) e `Maximum Pool Size=2`, sem cache além dos tokens e da lista
    de ferramentas, que vale 1 h.
  - Meta: até 100 MB medidos com `docker stats` em uso (FR-021).
  - A vigia roda em segundos, a cada 5 minutos.
- **Rationale**: o servidor tem 1,9 GiB e cerca de 30 contêineres; os plug-ins .NET atuais ficam entre 60 e 110 MB.

## R13. Riscos da Meta
- **Decision**:
  - O assistente responde só ao dono e só sobre o hub (FR-016). Assim deixa de ser um assistente "de uso geral" no
    sentido da política da Meta.
  - Se a Meta bloquear o app, a vigia registra o erro e o resto do hub segue.
  - O número de teste fica até o dono decidir por um número próprio; trocar é só mudar o `WHATSAPP_NUMERO_ID`.
- **Rationale**: premissas da spec.
