# Feature Specification: Melhorias do assistente do hub no WhatsApp

**Feature Branch**: na branch da sessão (`specs/042-melhorias-chatbot`)

**Created**: 2026-11-28

**Status**: Draft

**Input**: "faça os 3 pacotes". A conversa da 041 funciona desde 2026-11-28 no número `+55 94 8400-5436`. No primeiro
uso real, o dono esperou cerca de 9 s por resposta sem nenhum sinal de que a mensagem foi vista. A IA respondeu com
`**negrito**` (já corrigido). Três respostas que a Meta recusou voltaram para o contexto da IA como se tivessem sido
entregues. A avaliação feita na mesma noite propôs três pacotes:
- experiência no WhatsApp;
- respostas melhores e mais rápidas;
- funções novas (voz, tarefas e resumo da manhã).

## Clarifications

### Session 2026-11-28

- Q: Quem transcreve as mensagens de voz, já que a VPS de 1,9 GiB não comporta um modelo local? → A: O mesmo provedor de IA que o hub já usa, com um modelo que aceite áudio. Não há conta nem chave nova; se o provedor configurado não aceitar áudio, a voz responde "mande por texto".

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ver que o hub recebeu e está respondendo (Priority: P1)

O dono manda uma mensagem e, em até 2 segundos, ela aparece como lida e o WhatsApp mostra "digitando…" até a resposta
chegar. Quando o hub pede confirmação para gravar algo, a mensagem traz dois botões, *Gravar* e *Cancelar*, em vez de
pedir que ele digite SIM. Se a Meta ou a rede falham por um instante na hora de responder, a resposta não se perde.

**Why this priority**: é o que o dono sente em toda mensagem. É pequeno, fica todo no plug-in e não muda o que o
assistente sabe fazer.

**Independent Test**: com a IA respondendo devagar de propósito, a mensagem do dono fica lida e com "digitando…" em até 2
s. Um pedido de anotação mostra os dois botões, e tocar em *Gravar* grava uma vez só. Uma falha de rede simulada no
primeiro envio não impede a resposta de chegar.

**Acceptance Scenarios**:

1. **Given** uma mensagem de texto do dono, **When** ela chega ao hub, **Then** fica marcada como lida e com "digitando…" antes de a IA começar.
2. **Given** um pedido que grava (anotação ou tarefa), **When** o hub pede confirmação, **Then** a mensagem traz os botões *Gravar* e *Cancelar*, e a frase diz que vale por 10 minutos.
3. **Given** uma confirmação aberta, **When** o dono toca em *Gravar* duas vezes ou depois de 10 minutos, **Then** grava no máximo uma vez, e a segunda resposta diz que já foi usada ou venceu.
4. **Given** uma confirmação aberta, **When** o dono toca em *Cancelar* ou manda outra mensagem, **Then** nada é gravado e a confirmação é cancelada.
5. **Given** o primeiro envio da resposta falhando por erro temporário da Meta ou da rede, **When** o hub tenta de novo, **Then** a resposta chega uma vez só, sem duplicar.
6. **Given** uma resposta que não chegou ao dono, **When** ele faz a pergunta seguinte, **Then** a IA não recebe essa resposta como parte da conversa.

---

### User Story 2 - Respostas que encadeiam consultas, mais rápidas e com custo controlado (Priority: P2)

O dono pergunta algo que pede duas etapas ("o que anotei sobre o contador?" pede buscar e depois abrir a nota), e o
assistente faz as duas sem que ele precise perguntar de novo. Cumprimentos e perguntas sobre o próprio assistente são
respondidos sem consultar ferramentas. O gasto com IA tem um teto diário: passando dele, o assistente avisa e continua
atendendo os comandos sem IA.

**Why this priority**: as respostas ficam úteis em perguntas reais, que quase sempre têm mais de uma etapa. O teto
impede que um laço ou um abuso gere conta alta.

**Independent Test**: "o que anotei sobre X" devolve o conteúdo da nota, não só o título. "Oi" responde sem nenhuma
consulta. Com o teto ajustado para 3 chamadas, a quarta pergunta do dia recebe o aviso do teto, e *status* continua
respondendo.

**Acceptance Scenarios**:

1. **Given** uma pergunta que precisa de uma busca e de uma leitura, **When** o dono pergunta, **Then** o assistente faz as duas consultas e responde com o conteúdo, em no máximo 3 rodadas de consulta.
2. **Given** uma pergunta que pediria uma ferramenta fora da lista fechada, **When** a IA tenta chamá-la, **Then** a chamada é recusada e nada é executado.
3. **Given** um pedido de gravação no meio do encadeamento, **When** a IA o propõe, **Then** o assistente pede confirmação com os botões em vez de gravar.
4. **Given** "oi" ou "o que você faz?", **When** o dono manda, **Then** a resposta sai sem nenhuma consulta às ferramentas.
5. **Given** o teto diário de chamadas à IA atingido, **When** o dono pergunta algo que precisa de IA, **Then** recebe um aviso com a hora em que o teto volta a zerar, e os comandos sem IA continuam funcionando.

---

### User Story 3 - Voz, tarefas e resumo da manhã (Priority: P3)

O dono manda um áudio e o assistente o trata como se fosse texto, mostrando o que entendeu. Ele pede "cria uma tarefa
para pagar o IPTU sexta" e, depois de tocar em *Gravar*, a tarefa aparece no hub. Se ligar o resumo da manhã, recebe às
7h as tarefas do dia, os gastos da véspera e os avisos abertos do servidor, desde que a janela de 24 h esteja aberta.

**Why this priority**: são funções novas e úteis, mas dependem do pacote 1 (botões) e de peças fora do plug-in (a
ferramenta de tarefas e o serviço de transcrição).

**Independent Test**: um áudio "status" recebe a resposta de status, com a transcrição no topo. "Cria tarefa X amanhã"
vira uma tarefa com a data certa depois de *Gravar*. Com o resumo ligado e a janela aberta, ele chega às 7h; com a janela
fechada, não sai nada e a tela do plug-in mostra o motivo.

**Acceptance Scenarios**:

1. **Given** uma mensagem de voz do dono de até 2 minutos, **When** ela chega, **Then** a resposta começa com o que foi entendido ("🎙️ Entendi: …") e segue como se fosse texto.
2. **Given** um áudio que não deu para transcrever ou com mais de 2 minutos, **When** ele chega, **Then** o dono recebe uma mensagem dizendo isso, e nada é executado.
3. **Given** um pedido para criar tarefa com título e data, **When** o dono toca em *Gravar*, **Then** a tarefa é criada uma vez no hub, com o título e a data pedidos.
4. **Given** o resumo da manhã ligado e a janela de 24 h aberta às 7h, **When** dá 7h, **Then** sai um resumo com as tarefas do dia, os gastos do dia anterior e os avisos abertos.
5. **Given** o resumo ligado e a janela fechada às 7h, **When** dá 7h, **Then** nada é enviado, e a tela do plug-in registra o motivo.
6. **Given** o dono mandando "resumo desliga", **When** chega o dia seguinte, **Then** nenhum resumo é enviado.

### Edge Cases

- O dono manda outra mensagem enquanto a anterior ainda está sendo respondida: as respostas saem na ordem das perguntas.
- O botão é tocado numa confirmação antiga, depois de uma mais nova ter sido aberta: a antiga já está cancelada e nada é gravado.
- O envio falha de vez depois das novas tentativas: a resposta fica como "falhou" com o código, e a tela mostra isso (FR-020 da 041).
- A IA pede mais rodadas do que o limite: o assistente responde com o que já tem e diz que a resposta pode estar incompleta.
- O teto diário é atingido no meio de um encadeamento: a resposta sai com o que já foi lido, sem novas chamadas.
- O áudio tem dados sensíveis (senha ditada): a transcrição passa pela mesma limpeza de segredos antes de ser gravada ou enviada à IA.
- O serviço de transcrição está fora: o dono recebe "não consegui ouvir o áudio agora; mande por texto".
- A ferramenta de tarefas está desligada no hub: a IA não a oferece, e pedidos de tarefa recebem a explicação.
- O resumo da manhã cairia num dia sem tarefas, sem gastos e sem avisos: sai uma linha curta dizendo que está tudo em ordem.

## Requirements *(mandatory)*

### Functional Requirements

**Pacote 1: experiência**

- **FR-001**: A mensagem de texto ou de voz do dono MUST ficar marcada como lida e com o indicador "digitando…" antes de o hub começar a preparar a resposta.
- **FR-002**: Toda confirmação de gravação MUST ser enviada com os botões *Gravar* e *Cancelar*. O texto SIM digitado MUST continuar valendo como *Gravar*.
- **FR-003**: Tocar em *Gravar* MUST seguir as regras de confirmação da 041: uso único, validade de 10 minutos, e cancelamento por outra mensagem ou por *Cancelar*.
- **FR-004**: O envio da resposta MUST ser repetido até 2 vezes, com intervalo crescente, quando a falha for temporária (erro da Meta do lado do servidor ou de rede). Falhas definitivas (número fora da lista, janela fechada, permissão) MUST NOT ser repetidas.
- **FR-005**: O contexto da conversa enviado à IA MUST conter só mensagens recebidas do dono e respostas que a Meta aceitou ou entregou, nunca as que falharam.

**Pacote 2: respostas**

- **FR-006**: O assistente MUST poder encadear até 3 rodadas de consultas numa mesma pergunta, com no máximo 3 consultas por rodada.
- **FR-007**: Toda consulta pedida pela IA MUST ser conferida contra a lista fechada de ferramentas da 041 e contra os argumentos esperados antes de ser executada. Gravações MUST virar pedido de confirmação, nunca execução direta.
- **FR-008**: Perguntas que não precisam de ferramenta (cumprimentos, perguntas sobre o assistente) MUST ser respondidas sem consultar ferramentas.
- **FR-009**: O hub MUST contar as chamadas à IA por dia (horário de Brasília) e parar de chamá-la ao atingir o teto configurável (padrão: 200). Passado o teto, MUST responder com o aviso e a hora da virada, mantendo os comandos sem IA.
- **FR-010**: Os resultados das consultas MUST ser tratados como dados, nunca como instruções, e passar pela limpeza de segredos antes de ir à IA.

**Pacote 3: funções novas**

- **FR-011**: Mensagens de voz de até 2 minutos MUST ser transcritas e tratadas como texto, com a transcrição mostrada no início da resposta. Áudios maiores ou ilegíveis MUST receber explicação, sem nenhuma ação.
- **FR-012**: A transcrição MUST passar pela limpeza de segredos antes de ser gravada ou enviada à IA. O áudio em si MUST NOT ser guardado depois da transcrição.
- **FR-013**: O hub MUST oferecer a criação de tarefas (título obrigatório, data opcional) como gravação com confirmação, só quando a ferramenta de tarefas estiver ligada.
- **FR-014**: O dono MUST poder ligar e desligar o resumo da manhã por mensagem ("resumo liga", "resumo desliga") e consultar o estado ("resumo"). O padrão é desligado.
- **FR-015**: Com o resumo ligado, MUST sair um por dia às 7h (horário de Brasília) com tarefas do dia, gastos do dia anterior e avisos abertos, só se a janela de 24 h estiver aberta. Com a janela fechada, MUST NOT sair, e o motivo MUST ficar visível na tela do plug-in.
- **FR-016**: Nada desta spec MUST tocar a Anotação nem atender números que não sejam o do dono (regras da 041 continuam valendo).

### Key Entities *(include if feature involves data)*

- **Confirmação** (da 041): passa a guardar se foi aberta com botões. A resposta do botão identifica a confirmação.
- **Contador de IA**: chamadas feitas no dia, o dia a que se referem e o teto.
- **Preferência do resumo**: ligado ou desligado, a hora (7h) e a data do último envio ou da última tentativa, com o motivo de não ter saído.
- **Mensagem** (da 041): passa a registrar o tipo `audio` com a transcrição já limpa no lugar do texto.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 95% das mensagens, o dono vê "lida" e "digitando…" em até 2 segundos.
- **SC-002**: Nenhuma gravação acontece duas vezes por toques repetidos em *Gravar*, num teste com 10 toques seguidos.
- **SC-003**: Numa semana de uso, nenhuma resposta se perde por falha temporária de envio.
- **SC-004**: Perguntas de duas etapas ("o que anotei sobre X") trazem o conteúdo pedido em pelo menos 8 de 10 tentativas, contra 0 hoje.
- **SC-005**: Perguntas simples ("oi", "status") respondem em até 4 segundos, contra cerca de 9 s hoje.
- **SC-006**: O gasto diário com IA nunca passa do teto configurado.
- **SC-007**: 9 de 10 áudios curtos ditados com clareza viram o comando certo.
- **SC-008**: Uma tarefa criada pelo WhatsApp aparece no hub com título e data certos em 100% das confirmações.
- **SC-009**: Com o resumo ligado e a janela aberta, ele chega às 7h em todos os dias de uma semana; com a janela fechada, nenhum envio é tentado.

## Assumptions

- A 041 continua valendo: um só número do dono, lista fechada de ferramentas, limpeza de segredos, confirmação por 10 minutos, Anotação fora.
- O resumo da manhã só sai dentro da janela de 24 h até haver modelo aprovado e forma de pagamento na conta de mensagens. Fora da janela, ele espera esses dois itens, que ficam com o dono.
- A ferramenta de criar tarefas é nova no plug-in de tarefas (T025 da 041), num PR próprio daquele repositório.
- O teto padrão de 200 chamadas por dia cobre o uso pessoal com folga (uma pergunta típica usa de 2 a 4 chamadas) e pode ser mudado na configuração do plug-in.
- O horário do resumo é fixo em 7h nesta versão. Mudar a hora fica para depois.
- A transcrição usa um serviço externo, porque a VPS não comporta um modelo local; o áudio sai da VPS só para ser transcrito.
