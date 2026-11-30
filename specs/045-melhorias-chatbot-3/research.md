# Research: Melhorias do assistente no WhatsApp, terceira rodada

## R1. Agenda numa consulta só

- **Decisão**: o Tarefas ganha `tarefas_agenda(de, ate)` (até 31 dias, abertas, ordem de dia e hora) e
  `tarefas_obter(id)` (uma tarefa aberta pelo id).
- **Por quê**: em 29/11 a IA juntou `tarefas_do_dia` e `tarefas_listar` em 3 rodadas e terminou sem resposta.
  Com um período e as horas numa leitura só, uma consulta resolve "amanhã", "essa semana" e "sexta". O `tarefas_obter`
  devolve o título completo para a lista de tarefas, já que a linha da lista da Meta só leva 24 caracteres.
- **Alternativas**: chamar `tarefas_do_dia` um dia por vez (são várias rodadas para uma semana); só melhorar o texto de
  instruções da IA (não resolve período).

## R2. Repetir a rodada em que a IA não respondeu

- **Decisão**: quando `IIa.Conversar` devolve nulo, o laço espera 1 s e repete a mesma rodada, uma vez só. A repetição
  conta no teto. A falha soma 1 em `whatsapp_uso_ia.Falhas` do dia, com ou sem a repetição dar certo.
- **Por quê**: às 20:38 de 29/11 a IA falhou uma vez, e a pergunta seguinte, 3 minutos depois, foi respondida. Com uma
  repetição, essa falha não chegaria ao dono.
- **Alternativas**: repetir mais vezes (o prazo de 25 s por chamada já é longo); repetir só no fluxo JSON (o laço é o
  caminho principal).

## R3. Erros de gravação em português

- **Decisão**: o `Executar` classifica o resultado:
  - `erro: An error occurred invoking '<x>'` é erro técnico: repete uma vez e, falhando de novo, responde "Deu erro no
    <plug-in> e nada foi gravado. Tente de novo daqui a pouco.";
  - o resto de `erro: <texto>` vem do plug-in, que escreve em português (`McpException`): "Não consegui gravar: <texto>.";
  - `<plugin> não respondeu`: não repete e responde "Sem resposta do <plug-in>: pode ter gravado ou não. Confira no hub
    antes de pedir de novo.";
  - `<plugin> indisponível agora`: "<Plug-in> está fora do ar agora; nada foi gravado."

  O texto original fica em `Confirmacao.Resultado`.
- **Por quê**: o SDK do MCP esconde a exceção com a frase genérica em inglês, e nesse caso a gravação não aconteceu
  (a transação caiu). Prazo esgotado é incerto: repetir poderia gravar duas vezes, já que o `tarefas_criar` não é
  idempotente.
- **Alternativas**: repetir sempre (risco de duplicar); nunca repetir (a falha de 28/11 teria passado na segunda).

## R4. Áudio mais rápido

- **Decisão**:
  - a transcrição manda `reasoning: {effort: low, exclude: true}`, como o laço já faz;
  - quando `WHATSAPP_IA_MODELO_AUDIO` está definido, a transcrição usa esse modelo;
  - o tempo da transcrição vai para a mensagem do dono (`TranscricaoMs`), e a tela mostra a média.
- **Por quê**: o modelo da VPS (gemini-3.6-flash) raciocina por padrão, e a transcrição ia sem limitar o raciocínio.
  A medida separada mostra se o modelo de áudio vale a pena.
- **Alternativa descartada**: mandar o áudio direto para o laço, numa chamada só. Os comandos sem IA (status, SIM,
  "não"), a trava e o histórico precisam do texto antes da IA. Uma gravação que encerra o laço também deixaria a
  mensagem sem transcrição.

## R5. Vários pedidos numa confirmação

- **Decisão**:
  - o laço junta todas as gravações válidas da mesma rodada, até 3;
  - com uma, nada muda;
  - com duas ou três, a confirmação fica com `Ferramenta = "lote"` e `Argumentos = {"itens":[{"ferramenta":…,"argumentos":…}]}`,
    e o resumo é a lista dos resumos (arquivo e desfazer ficam fora do lote: têm preparo próprio na confirmação);
  - *Gravar* executa em ordem, e cada item ganha uma linha ("Feito: …" ou "Não consegui …");
  - o assunto de um lote junta os assuntos dos itens.
- **Por quê**: sem tabela nova, e as regras de uso único, prazo, SIM e "não" já valem para a linha da confirmação.
- **Alternativas**: uma confirmação por item (dois pares de botões, e o segundo pedido parece concorrer com o primeiro);
  gravar sem confirmar (fere o FR-014 da 041).

## R6. Adiar pelo lembrete

- **Decisão**:
  - o lembrete sozinho leva os botões `feito:<aviso>`, `adiar:<aviso>:1h` ("+1 hora") e `adiar:<aviso>:amanha`
    ("Amanhã");
  - o botão lê o aviso (`Referencia` = id da tarefa, `Titulo`, `PrevistoPara`) e soma 1 h ou 1 dia ao `PrevistoPara`,
    no horário de Brasília (UTC−3);
  - o resultado vira `tarefas_editar {id, titulo_atual, data, hora}` com confirmação.
- **Por quê**: a conta parte do lembrete, e não da hora do toque. Um toque atrasado não empurra o lembrete para mais tarde
  que o pedido. Passar da meia-noite muda a data.
- **Alternativa**: perguntar "para quando?" (volta a exigir escrever).

## R7. Lista de tarefas para agir

- **Decisão**:
  - a ferramenta local `whatsapp.tarefas_para_agir {pergunta, tarefas: [{id, titulo, data?}]}` (2 a 10) vira a lista
    interativa, com os ids `tarefa:<id>`;
  - no `list_reply` com esse prefixo, o plug-in chama `tarefas.tarefas_obter` e responde com o título completo, a data e
    os botões `tarefa:<id>:concluir` (Concluir), `tarefa:<id>:amanha` (Amanhã) e `tarefa:<id>:semana` (Próxima semana);
  - cada botão chama `tarefas_obter` de novo, para ter o título atual, e abre a confirmação de `tarefas_editar`.
- **Por quê**: o título que confere a tarefa vem do Tarefas, não da IA nem da linha cortada da lista. Uma tarefa
  concluída no app no meio do caminho responde "não encontrada".
- **Alternativas**: o `whatsapp.escolher` de sempre, com a escolha voltando à IA (mais uma chamada de IA, sem botões
  certos); gravar no toque do botão (fere o FR-019).
