# Feature Specification: Melhorias do assistente no WhatsApp, terceira rodada

**Feature Branch**: na branch da sessão (`specs/045-melhorias-chatbot-3`)

**Created**: 2026-11-29

**Status**: Draft

**Input**: "Faça todas as 7 melhorias". Veio da avaliação das conversas reais de 28 e 29/11, lidas no banco. Antes dela já
saiu uma correção (hub-whatsapp `e2ff4f3`):
- uma confirmação nova não cancela a anterior;
- o histórico vai para a IA com registros neutros;
- a trava pega "vou agendar";
- a última rodada da IA pede a resposta.

O que ficou pendente:
1. "Quais são os meus lembretes pra amanhã?" levou 13 s e várias rodadas da IA, porque não havia uma consulta direta.
2. A IA ficou fora uma vez, às 20:38 de 29/11, e voltou na mensagem seguinte. O dono recebeu "A IA está fora".
3. Uma gravação falhou com o erro técnico em inglês: "Não consegui gravar (erro: An error occurred invoking 'tarefas_criar')".
4. As respostas a áudio levaram de 9 a 13 s.
5. Dois pedidos num áudio só ("me lembra da daily às 7 e de acordar o meu amor às 8") viram, no máximo, uma gravação.
6. O lembrete só tem o botão *Feito*; adiar exige escrever.
7. "Minhas tarefas?" responde com texto, e agir numa tarefa exige escrever o nome dela.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Perguntar a agenda numa consulta só (Priority: P1)

O dono pergunta "quais são os meus lembretes pra amanhã?" ou "o que tenho essa semana?". O bot responde numa rodada, com
as tarefas e os horários do período, sem encadear consultas.

**Why this priority**: é a pergunta mais comum depois de criar um lembrete. Hoje ela é a mais lenta e foi a que saiu sem
resposta.

**Independent Test**: com 2 lembretes amanhã e 1 tarefa sem hora, a pergunta é respondida com as 3, com a hora dos
lembretes, e a IA faz uma consulta só.

**Acceptance Scenarios**:

1. **Given** 2 lembretes amanhã (7h e 8h) e 1 tarefa sem hora, **When** o dono pergunta pelos lembretes de amanhã,
   **Then** a resposta lista os 2 lembretes com a hora e diz que há 1 tarefa sem hora, numa consulta só.
2. **Given** tarefas de segunda a sexta, **When** o dono pergunta "o que tenho essa semana?", **Then** a resposta vem
   agrupada por dia.

---

### User Story 2 - Falhas ditas em português e tentadas de novo (Priority: P1)

Quando a IA não responde por um instante, o bot tenta mais uma vez antes de dizer que ela está fora. Quando uma gravação
falha, o dono lê em português o que aconteceu e se algo pode ter ficado gravado. O erro técnico fica só no log, e as
falhas da IA aparecem na tela de medidas.

**Why this priority**: as duas falhas de 28 e 29/11 deixaram o dono sem saber se devia repetir o pedido.

**Independent Test**:
- Com a IA falhando só na primeira chamada, a pergunta é respondida normalmente.
- Com o Tarefas devolvendo erro, a resposta é "Deu erro no Tarefas e nada foi gravado. Tente de novo daqui a pouco.", sem
  texto em inglês.

**Acceptance Scenarios**:

1. **Given** a IA falha uma vez e responde na segunda, **When** o dono pergunta algo, **Then** ele recebe a resposta, e
   a falha conta na tela de medidas.
2. **Given** a IA falha duas vezes seguidas, **When** o dono pergunta, **Then** recebe "A IA está fora…" como hoje.
3. **Given** o plug-in devolve um erro de negócio em português (ex.: "o título não confere"), **When** o dono toca
   *Gravar*, **Then** a resposta mostra esse motivo.
4. **Given** o plug-in não responde (prazo esgotado), **When** o dono toca *Gravar*, **Then** a resposta diz que pode ter
   gravado ou não e pede para conferir no hub antes de repetir.
5. **Given** o plug-in devolve erro técnico, **When** o dono toca *Gravar*, **Then** o bot tenta de novo uma vez. Se
   falhar de novo, diz que nada foi gravado.

---

### User Story 3 - Áudio mais rápido (Priority: P2)

A transcrição do áudio deixa de "pensar" antes de transcrever e pode usar um modelo próprio, mais rápido. A tela de
medidas mostra quanto do tempo de resposta foi a transcrição.

**Why this priority**: o áudio é o jeito mais usado de pedir lembretes, e a demora faz o dono mandar o segundo pedido
antes de ver o primeiro.

**Independent Test**: com o modelo de áudio configurado, a transcrição usa esse modelo e o pedido vai com o raciocínio
desligado. A tela mostra o tempo médio de transcrição.

**Acceptance Scenarios**:

1. **Given** `WHATSAPP_IA_MODELO_AUDIO` definido, **When** chega um áudio, **Then** a transcrição usa esse modelo.
2. **Given** a variável vazia, **When** chega um áudio, **Then** vale o modelo da IA do dono, com o raciocínio desligado.
3. **Given** 10 áudios respondidos, **When** o dono abre a tela, **Then** vê o tempo médio de transcrição separado do total.

---

### User Story 4 - Vários pedidos numa mensagem (Priority: P2)

"Me lembra da daily às 7 e de acordar o meu amor às 8" vira uma confirmação com os 2 itens. Um *Gravar* grava os dois, e
a resposta diz o que deu certo em cada um.

**Why this priority**: foi o caso da conversa de 29/11. Falar dois pedidos de uma vez é natural no áudio.

**Independent Test**: a IA pede 2 `tarefas_criar` na mesma rodada, e a confirmação lista os 2. *Gravar* chama a
ferramenta 2 vezes, e a resposta tem uma linha por item.

**Acceptance Scenarios**:

1. **Given** 2 gravações válidas na mesma rodada, **When** o bot pede confirmação, **Then** a mensagem lista as 2 e traz
   um par de botões só.
2. **Given** a confirmação com 2 itens, **When** um falha e o outro grava, **Then** a resposta diz "Feito" num e "Não
   consegui" no outro.
3. **Given** mais de 3 gravações pedidas, **When** o bot monta a confirmação, **Then** só as 3 primeiras entram, e a
   mensagem diz que o resto deve ser pedido de novo.

---

### User Story 5 - Adiar pelo lembrete (Priority: P2)

O lembrete chega com 3 botões: *Feito*, *+1 hora* e *Amanhã*. *+1 hora* move o lembrete para uma hora depois, e
*Amanhã* para o mesmo horário do dia seguinte. As duas ações passam pela confirmação de sempre.

**Why this priority**: adiar é o que mais se faz com um lembrete, e hoje exige escrever.

**Independent Test**: no lembrete das 7h de 30/11, *+1 hora* abre a confirmação "alteração na tarefa …: data para
30/11, lembrete às 08:00", e *Gravar* grava isso.

**Acceptance Scenarios**:

1. **Given** um lembrete das 23:30, **When** o dono toca *+1 hora*, **Then** o lembrete passa para 00:30 do dia seguinte.
2. **Given** um lembrete das 7h, **When** o dono toca *Amanhã*, **Then** a confirmação traz o dia seguinte às 07:00.
3. **Given** a tarefa já concluída ou apagada, **When** o dono toca *+1 hora*, **Then** a resposta diz que a tarefa não
   foi encontrada, e nada é gravado.

---

### User Story 6 - Agir nas tarefas pela lista (Priority: P3)

Quando o dono pergunta pelas tarefas e há de 2 a 10, a resposta vem como lista interativa. Tocar numa tarefa mostra os
botões *Concluir*, *Amanhã* e *Próxima semana*, e cada um abre a confirmação.

**Why this priority**: tira o atrito de escrever o nome da tarefa, mas a pergunta já funciona por texto.

**Independent Test**: com 3 tarefas abertas, "minhas tarefas?" chega como lista. Escolher a segunda mostra os 3 botões,
e *Concluir* abre a confirmação de concluir essa tarefa, pelo id.

**Acceptance Scenarios**:

1. **Given** 3 tarefas abertas, **When** o dono pergunta "minhas tarefas?", **Then** recebe a lista com as 3, título e
   data.
2. **Given** a lista, **When** o dono toca numa tarefa, **Then** recebe o título completo, a data e os 3 botões.
3. **Given** os botões, **When** toca *Próxima semana*, **Then** a confirmação traz a data de 7 dias depois, mantendo a hora.
4. **Given** 1 tarefa ou mais de 10, **When** pergunta, **Then** a resposta é texto, como hoje.

---

### Edge Cases

- Lembrete adiado para depois das 22h: segue a regra da 044, e sai no resumo da manhã.
- *+1 hora* tocado duas vezes: a segunda confirmação troca a primeira, porque é o mesmo item.
- Lista de tarefas tocada depois de a tarefa ser concluída no app: a busca pelo id diz que ela não foi encontrada.
- Confirmação com vários itens em que o dono responde "não": cancela todos.
- Transcrição com modelo de áudio que não aceita áudio: cai no modelo da IA do dono. Sem os dois, vale "Não consegui
  ouvir o áudio agora".
- Falha da IA no meio do laço: a nova tentativa repete só a rodada que falhou.
- Um item da confirmação com vários itens pode dar resultado incerto ("não respondeu"): nenhum item é refeito
  automaticamente.

## Requirements *(mandatory)*

### Functional Requirements

**Agenda (US1)**

- **FR-001**: O Tarefas DEVE ter a leitura `tarefas_agenda(de, ate)`: tarefas abertas com data no período (até 31
  dias), em ordem de dia e hora, com id, título, data e hora do lembrete.
- **FR-002**: O WhatsApp DEVE pôr `tarefas_agenda` na lista de leituras permitidas, e o texto de instruções da IA DEVE
  mandar usá-la para perguntas sobre um dia ou um período.
- **FR-003**: O Tarefas DEVE ter a leitura `tarefas_obter(id)`, que devolve uma tarefa aberta pelo id, com título
  completo, data e hora.

**Falhas (US2)**

- **FR-004**: Quando a IA não responder, o bot DEVE repetir a mesma rodada uma vez, depois de 1 s, antes de dizer que ela
  está fora. A repetição conta no teto diário.
- **FR-005**: Cada falha da IA DEVE ser contada por dia, e a tela de medidas DEVE mostrar o total.
- **FR-006**: A resposta a uma gravação com erro DEVE estar em português e dizer se algo pode ter ficado gravado:
  - erro de negócio em português (mensagem do plug-in): "Não consegui gravar: <motivo>.";
  - erro técnico ("An error occurred invoking …"): "Deu erro no <plug-in> e nada foi gravado. Tente de novo daqui a pouco.";
  - "não respondeu": "Sem resposta do <plug-in>: pode ter gravado ou não. Confira no hub antes de pedir de novo.";
  - "indisponível agora": "<Plug-in> está fora do ar agora; nada foi gravado."
- **FR-007**: Uma gravação que voltou com erro técnico DEVE ser repetida uma vez. Prazo esgotado e erro de negócio NÃO
  DEVEM ser repetidos.
- **FR-008**: O texto original do erro DEVE ficar no resultado da confirmação, nunca na resposta ao dono.

**Áudio (US3)**

- **FR-009**: A transcrição DEVE usar o modelo `WHATSAPP_IA_MODELO_AUDIO` quando ele estiver definido. Senão, vale o
  modelo da IA do dono. O pedido vai com o raciocínio desligado.
- **FR-010**: O tempo da transcrição DEVE ser guardado na mensagem do dono, e a tela de medidas DEVE mostrar a média.

**Vários pedidos (US4)**

- **FR-011**: As gravações válidas pedidas na mesma rodada, até 3, DEVEM virar uma confirmação só, com o resumo de cada
  item montado pelo plug-in.
- **FR-012**: *Gravar* DEVE executar os itens em ordem e responder uma linha por item. Uma falha não impede os outros
  itens.
- **FR-013**: A confirmação com vários itens DEVE seguir as regras da 042 e da correção de 29/11: uso único, 10 minutos,
  SIM, "não" e troca por um pedido do mesmo assunto.

**Adiar (US5)**

- **FR-014**: O lembrete que sai sozinho DEVE trazer os botões *Feito*, *+1 hora* e *Amanhã*.
- **FR-015**: *+1 hora* e *Amanhã* DEVEM abrir a confirmação de `tarefas_editar` com a nova data e a nova hora no
  horário de Brasília. A conta parte do horário previsto do lembrete, e não do toque.

**Lista de tarefas (US6)**

- **FR-016**: A IA DEVE ter a ferramenta local `whatsapp.tarefas_para_agir` (pergunta e de 2 a 10 tarefas com id, título
  e data). Ela vira uma lista interativa em que o id de cada linha é `tarefa:<id>`.
- **FR-017**: Escolher uma linha `tarefa:<id>` DEVE buscar a tarefa com `tarefas_obter` e responder com o título
  completo, a data e os botões *Concluir*, *Amanhã* e *Próxima semana*.
- **FR-018**: Cada botão DEVE abrir a confirmação de `tarefas_editar`, com o título que veio do Tarefas:
  - *Concluir*: `concluida`;
  - *Amanhã*: a data do dia seguinte ao de hoje;
  - *Próxima semana*: a data de 7 dias depois da data da tarefa, ou de hoje se ela não tiver data.

  As duas últimas mantêm a hora.

**Gerais**

- **FR-019**: Nenhuma ação nova grava sem a confirmação com *Gravar* ou SIM.
- **FR-020**: Tudo continua funcionando sem as variáveis novas.

### Key Entities

- **Confirmação** (existente): passa a aceitar vários itens. A ferramenta `lote` e os argumentos
  `{"itens": [{ferramenta, argumentos}]}` ficam nas mesmas colunas.
- **Uso da IA por dia** (existente): ganha a contagem de falhas.
- **Mensagem** (existente): ganha a duração da transcrição, em ms.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A pergunta pela agenda de um dia é respondida com 1 consulta e em até 2 chamadas à IA.
- **SC-002**: Nenhuma resposta ao dono contém o texto "An error occurred".
- **SC-003**: Uma falha passageira da IA não vira "A IA está fora".
- **SC-004**: Um áudio com 2 pedidos de gravação vira 1 confirmação, e um *Gravar* grava os 2.
- **SC-005**: Adiar um lembrete leva 2 toques (*+1 hora* e *Gravar*), sem escrever.
- **SC-006**: Concluir uma tarefa a partir de "minhas tarefas?" leva até 4 toques, sem escrever.
- **SC-007**: A tela de medidas mostra o tempo médio de transcrição e as falhas da IA do dia.

## Assumptions

- A Meta permite até 3 botões de resposta por mensagem e até 10 linhas na lista; o título de uma linha tem até 24
  caracteres. Por isso o título completo vem do `tarefas_obter`.
- O raciocínio desligado vale para modelos que aceitam o parâmetro e é ignorado pelos outros. A medida ainda não mostra a
  diferença; o modelo de áudio é opcional.
- Uma chamada única para áudio e resposta foi descartada: comandos sem IA, o SIM e o histórico precisam do texto antes da
  IA (ver `research.md`).
- Os botões de ação abrem a confirmação, como o *Feito* da 044, em vez de gravar no toque.
