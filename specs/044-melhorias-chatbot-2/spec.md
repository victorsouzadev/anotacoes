# Feature Specification: Melhorias do assistente no WhatsApp, segunda rodada

**Feature Branch**: na branch da sessão (`specs/044-melhorias-chatbot-2`)

**Created**: 2026-11-29

**Status**: Draft

**Input**: "Faça as 4". Desde a 042, o assistente no WhatsApp entende voz, grava e edita tarefas com os botões *Gravar* e
*Cancelar* e manda o resumo da manhã. Mas ele só fala quando o dono fala primeiro. A avaliação de 2026-11-29 propôs quatro
pacotes:
- A: lembretes e alertas que chegam sozinhos;
- B: lançar gasto pelo WhatsApp;
- C: conversa mais esperta;
- D: cuidar do próprio bot.

Os quatro valem para os plug-ins `whatsapp`, `financas`, `tarefas` e `cerebro`, na mesma VPS de 1,9 GiB. O uso é pessoal,
só o dono. Nada grava sem confirmação.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Lembrete na hora pedida (Priority: P1)

O dono escreve ou fala "me lembra amanhã às 9h de pagar o IPTU". O hub mostra o que vai gravar ("lembrete amanhã, 30/11,
às 9h: pagar o IPTU") com os botões *Gravar* e *Cancelar*. Gravado, o lembrete vira uma tarefa com data e horário, e na
hora marcada chega no WhatsApp: "⏰ Pagar o IPTU". A mensagem traz o botão *Feito*, que conclui a tarefa, também com
confirmação.

**Why this priority**: é a função que transforma o bot de quem responde em quem lembra. Ela usa o que já existe (tarefas,
botões, janela de 24 h) e não depende de plug-in novo.

**Independent Test**: um lembrete pedido para daqui a 2 minutos chega nesse minuto, com o texto pedido, e o botão *Feito*
conclui a tarefa. Um lembrete pedido para as 23h fica para o resumo da manhã seguinte.

**Acceptance Scenarios**:

1. **Given** o pedido "me lembra amanhã às 9h de pagar o IPTU", **When** o dono toca em *Gravar*, **Then** nasce uma tarefa
   "Pagar o IPTU" com vencimento em 30/11 e lembrete às 9h, horário de Brasília.
2. **Given** um lembrete gravado para as 9h, **When** chega 9h, **Then** o dono recebe a mensagem em até 1 minuto, uma vez só,
   mesmo que o hub reinicie nesse intervalo.
3. **Given** um lembrete dentro do silêncio (22h às 7h), **When** chega a hora, **Then** nada é enviado na hora, e o lembrete
   aparece no resumo da manhã com o horário original.
4. **Given** a janela de 24 h fechada, **When** chega a hora, **Then** o hub manda o modelo aprovado pela Meta ("você tem um
   aviso do hub às 9h; responda para ver"). Quando o dono responde, o texto do lembrete chega. Sem modelo aprovado ou sem
   forma de pagamento, o lembrete espera a próxima conversa do dono e chega assim que ele escrever.
5. **Given** um pedido sem horário ("me lembra amanhã de ligar pro banco"), **When** o hub monta a confirmação, **Then** ele
   usa 9h como horário e diz isso no resumo, para o dono trocar se quiser.

---

### User Story 2 - Avisos do dia: tarefas que vencem e orçamento que estoura (Priority: P1)

No fim da tarde, se há tarefas que vencem hoje e seguem abertas, o hub manda uma mensagem só com a lista. Quando uma
categoria do orçamento do mês passa de 80% e depois de 100%, o dono recebe um aviso por limite, por mês. Tudo respeita o
silêncio das 22h às 7h.

**Why this priority**: é o mesmo trilho de envio da história 1, com o dado que já está no hub. Evita esquecer o que vence
hoje e gastar além do planejado sem perceber.

**Independent Test**: com duas tarefas abertas vencendo hoje, o aviso das 18h lista as duas, numa mensagem. Um lançamento
que leva "Alimentação" de 75% para 85% gera um aviso de 80%, e um segundo lançamento acima de 100% gera o outro. Nenhum
deles se repete no mesmo mês.

**Acceptance Scenarios**:

1. **Given** tarefas abertas vencendo hoje, **When** chega 18h, **Then** o dono recebe uma mensagem com até 10 delas (e "mais
   N" se passar disso). Sem tarefa aberta vencendo hoje, nada é enviado.
2. **Given** a categoria "Alimentação" em 82% do orçado no mês, **When** o hub confere o orçamento, **Then** manda "Alimentação
   passou de 80% do orçamento de novembro: R$ 820 de R$ 1.000", uma vez no mês.
3. **Given** o aviso de 80% já mandado, **When** a categoria passa de 100%, **Then** chega o aviso de 100%, uma vez no mês.
4. **Given** o dono mandou `avisos desliga`, **When** chega um aviso, **Then** nada é enviado até `avisos liga`. O resumo da
   manhã e os lembretes pedidos continuam.

---

### User Story 3 - Lançar um gasto pelo WhatsApp (Priority: P2)

O dono manda a foto de um comprovante ou de uma nota fiscal, ou escreve ou fala "gastei 30 no mercado". O hub lê valor,
data, estabelecimento e sugere a categoria, e pergunta: "Lançar R$ 42,90 em Alimentação (Supermercado Bom Preço), hoje?",
com *Gravar* e *Cancelar*. Gravado, o lançamento aparece nas Finanças como qualquer outro. "Desfaz o último" apaga o
lançamento que o bot fez nos últimos 10 minutos, também com confirmação.

**Why this priority**: é a função mais útil no dia a dia, mas toca o dinheiro e pede uma escrita nova nas Finanças, que
hoje o assistente só lê.

**Independent Test**: a foto de um cupom com total de R$ 42,90 gera a confirmação com esse valor, e *Gravar* cria um
lançamento só. "Desfaz o último" logo depois apaga esse lançamento e nenhum outro.

**Acceptance Scenarios**:

1. **Given** a foto de um comprovante legível, **When** o hub lê, **Then** a confirmação traz valor, data, estabelecimento e
   categoria sugerida, e nada é gravado antes de *Gravar*.
2. **Given** "gastei 30 no mercado", **When** o hub entende, **Then** a confirmação é "Lançar R$ 30,00 em Alimentação, hoje?".
3. **Given** uma foto ilegível, ou sem valor, **When** o hub lê, **Then** ele diz o que não conseguiu ler e não pede para gravar.
4. **Given** um lançamento feito pelo bot há 4 minutos, **When** o dono manda "desfaz o último" e toca em *Gravar*, **Then**
   aquele lançamento some das Finanças. Passados 10 minutos, ou para lançamentos que o bot não fez, o hub diz que não dá
   e que dá pela tela das Finanças.
5. **Given** o teto diário de IA atingido, **When** chega uma foto, **Then** o hub diz que o limite do dia acabou e não lê
   a imagem.

---

### User Story 4 - Conversa mais esperta (Priority: P2)

O dono responde a uma mensagem antiga do bot citando-a ("essa aí, muda pra sexta"), e o hub entende de qual ele fala.
Quando há várias tarefas com o mesmo nome, aparece uma lista para tocar em vez de "qual delas?". "Feito o IPTU" conclui a
tarefa, e "manda aquela nota pra Projetos" move a captura do Cérebro, sempre com confirmação. Uma foto sem pedido de
gasto, ou um PDF, vira uma captura no Cérebro com o texto extraído.

**Why this priority**: tira atrito de conversas que já existem e reaproveita o que o Cérebro já sabe fazer.

**Independent Test**: responder citando o lembrete de ontem com "adia pra sexta" monta a confirmação da tarefa certa.
Pedir para concluir "IPTU" com duas tarefas parecidas mostra uma lista com as duas, e tocar numa leva à confirmação
dela. Um PDF de 2 páginas vira uma captura na Inbox do Cérebro com o texto.

**Acceptance Scenarios**:

1. **Given** uma resposta citando uma mensagem do bot, **When** o hub monta a resposta, **Then** o texto da mensagem citada
   entra como contexto, e a ação vale para o item dela.
2. **Given** um pedido que casa com 2 a 10 itens, **When** o hub precisa escolher, **Then** mostra uma lista interativa com
   eles. Com mais de 10, pede para o dono ser mais específico.
3. **Given** "feito o IPTU" com uma só tarefa aberta desse nome, **When** o dono toca em *Gravar*, **Then** a tarefa fica
   concluída.
4. **Given** "manda a nota do orçamento pra Projetos", **When** o dono toca em *Gravar*, **Then** a captura sai da Inbox
   para a pasta de projetos do Cérebro.
5. **Given** uma foto sem legenda de gasto, ou um PDF, **When** chega, **Then** o hub pergunta se é um gasto (foto) ou
   grava como captura no Cérebro, com confirmação, guardando o arquivo e o texto extraído.

---

### User Story 5 - Saber como o bot está (Priority: P3)

Na tela do WhatsApp no hub, o dono vê:
- o tempo de resposta (média e o pior caso usual) do dia e da semana;
- o uso de IA no dia e no mês, com o custo estimado;
- os erros da Meta por tipo;
- quantas mensagens saíram dentro e fora da janela.

Quando o uso de IA do dia chega a 80% do teto, ele recebe um aviso, uma vez por dia. Uma vez por dia, um teste passa por
todo o caminho de uma mensagem (assinatura, filtro, gravação e resposta), sem gastar IA nem mandar nada no WhatsApp. Se
falhar, a vigia avisa como avisa do servidor.

**Why this priority**: nada disso muda o uso, mas evita descobrir um problema só quando o bot não responde.

**Independent Test**: depois de 20 mensagens, a tela mostra o tempo médio e o pior caso usual, o uso de IA e o custo. Com
o webhook quebrado de propósito, o teste diário falha e a vigia avisa uma vez.

**Acceptance Scenarios**:

1. **Given** mensagens respondidas hoje, **When** o dono abre a tela, **Then** vê o tempo médio e o tempo que 95% delas não
   passaram, hoje e nos últimos 7 dias.
2. **Given** o uso de IA, **When** o dono abre a tela, **Then** vê chamadas e custo estimado do dia e do mês, e o teto.
3. **Given** o uso do dia chegou a 80% do teto, **When** chega a próxima chamada, **Then** o dono recebe um aviso, uma vez
   no dia.
4. **Given** o teste diário, **When** ele roda, **Then** não chama a IA, não manda nada para a Meta e não aparece no
   histórico da conversa. Se não passar, a vigia avisa como um incidente, e avisa de novo quando voltar a passar.

---

### Edge Cases

- **Hub fora do ar na hora do lembrete**: ao voltar, o lembrete atrasado chega uma vez, com "(atrasado, era para as 9h)".
  Passado de 12 horas, ele vai no próximo resumo da manhã.
- **Horário ambíguo** ("às 8"): de 7h a 11h vale de manhã. Antes das 7h, ou depois das 11h, vale a próxima ocorrência e
  o resumo diz qual.
- **Lembrete no passado** ("me lembra hoje às 8h" às 10h): o hub pergunta se é amanhã e não grava sozinho.
- **Tarefa concluída antes da hora**: o lembrete não é mandado.
- **Tarefa apagada ou com data trocada pela tela**: o lembrete segue a tarefa. Se ela some, o lembrete não é mandado.
- **Valor com vírgula, ponto ou "trinta reais"**: todos viram o mesmo valor, em reais.
- **Comprovante em outra moeda**: o hub diz que só lança em reais.
- **Duas fotos do mesmo comprovante**: a segunda avisa que já há um lançamento igual (mesmo valor e dia, nos últimos 10
  minutos) antes de pedir para gravar.
- **"Desfaz" depois de outro desfaz**: desfaz só o lançamento mais recente do bot, um por vez.
- **Mensagem citada que o hub não guardou** (mais de 30 dias ou de outra conversa): segue sem esse contexto e diz isso.
- **Lista interativa em que o dono não toca e escreve outra coisa**: a lista deixa de valer.
- **PDF grande**: acima de 10 páginas ou 10 MB, o hub grava só o arquivo, sem o texto, e diz isso.
- **Orçamento mudado no meio do mês**: o aviso usa o orçado da hora da conferência e não repete um limite já avisado.
- **Teste diário no meio de uma conversa real**: não atrapalha a conversa nem os botões abertos.
- **Muitos avisos juntos** (por exemplo, depois do silêncio): eles saem num resumo único, em vez de uma mensagem por aviso.

## Requirements *(mandatory)*

### Functional Requirements

**Lembretes e avisos (US1 e US2)**

- **FR-001**: O assistente DEVE entender pedidos de lembrete com data e hora em português ("amanhã às 9h", "sexta de
  manhã", "daqui a 2 horas", "dia 5 às 14h30") e montar a confirmação com data, hora e texto antes de gravar.
- **FR-002**: Um lembrete gravado DEVE ser uma tarefa do hub, com vencimento e horário. Ele aparece nas telas das Tarefas
  e não existe à parte delas.
- **FR-003**: O hub DEVE mandar cada lembrete uma vez, em até 1 minuto da hora marcada, mesmo com reinício no meio.
- **FR-004**: O hub DEVE mandar, às 18h, a lista das tarefas abertas que vencem no dia, numa mensagem só. Sem tarefa, não
  manda nada.
- **FR-005**: O hub DEVE avisar quando uma categoria do orçamento do mês passa de 80% e de 100%, uma vez por limite, por
  categoria e por mês.
- **FR-006**: Entre 22h e 7h (Brasília), o hub NÃO DEVE mandar lembretes nem avisos. O que cair nesse horário entra no
  resumo da manhã seguinte.
- **FR-007**: Com a janela de 24 h aberta, o aviso DEVE sair em texto livre. Fechada, DEVE sair pelo modelo aprovado
  pela Meta, que só diz que há aviso e o horário. O texto do aviso chega quando o dono responde.
- **FR-008**: Sem modelo aprovado ou sem forma de pagamento, o aviso DEVE ficar pendente e sair na próxima mensagem do
  dono, sem se perder.
- **FR-009**: O dono DEVE poder ligar e desligar os avisos automáticos (`avisos liga` e `avisos desliga`), sem mexer nos
  lembretes pedidos nem no resumo da manhã.
- **FR-010**: Vários avisos que saem juntos DEVEM ir numa mensagem só.
- **FR-011**: A mensagem de lembrete DEVE ter o botão *Feito*, que conclui a tarefa depois de confirmar.

**Gastos (US3)**

- **FR-012**: O assistente DEVE ler foto de comprovante ou nota, texto e áudio e sugerir valor, data, estabelecimento e
  categoria. Ele DEVE pedir confirmação com *Gravar* e *Cancelar* antes de lançar.
- **FR-013**: O lançamento DEVE nascer nas Finanças como um lançamento manual comum, marcado como vindo do WhatsApp. Ele
  é visível, editável e apagável pela tela das Finanças.
- **FR-014**: As categorias sugeridas DEVEM ser as que existem nas Finanças do dono. Sem uma que sirva, o hub sugere
  "Outros" e diz isso.
- **FR-015**: "Desfaz o último" DEVE apagar, com confirmação, só o lançamento mais recente feito pelo bot nos últimos 10
  minutos.
- **FR-016**: Um lançamento igual a outro feito pelo bot nos últimos 10 minutos (mesmo valor e dia) DEVE ser avisado antes
  da confirmação.
- **FR-017**: Ler uma imagem ou um PDF DEVE contar no teto diário de IA.
- **FR-018**: A escrita nova nas Finanças DEVE aceitar só lançamentos do próprio dono, em reais, e só depois do toque em
  *Gravar*. Nenhuma outra escrita financeira (contas, metas, faturas) entra nesta spec.

**Conversa (US4)**

- **FR-019**: Uma resposta citando uma mensagem guardada DEVE levar o texto dela como contexto para a IA.
- **FR-020**: Quando um pedido casa com 2 a 10 itens, o hub DEVE oferecer uma lista interativa. Tocar num item segue para
  a confirmação dele.
- **FR-021**: O assistente DEVE concluir tarefas e mover capturas do Cérebro para uma pasta, sempre com confirmação.
- **FR-022**: Foto sem pedido de gasto e PDF DEVEM poder virar captura no Cérebro, com o arquivo e o texto extraído,
  depois de confirmar.

**Cuidar do bot (US5)**

- **FR-023**: A tela do WhatsApp DEVE mostrar o tempo de resposta (média e percentil 95) do dia e dos últimos 7 dias,
  contado da chegada da mensagem ao envio da resposta.
- **FR-024**: A tela DEVE mostrar o uso de IA (chamadas e custo estimado em reais) do dia e do mês, e o teto.
- **FR-025**: A tela DEVE mostrar os erros da Meta dos últimos 7 dias por código, com a descrição em português dos mais
  comuns.
- **FR-026**: A tela DEVE mostrar quantas mensagens saíram dentro e fora da janela no mês, e o custo estimado das de fora.
- **FR-027**: O hub DEVE avisar uma vez por dia quando o uso de IA chegar a 80% do teto.
- **FR-028**: Um teste diário DEVE percorrer o caminho de uma mensagem do dono (assinatura, filtro, gravação e resposta).
  Ele NÃO DEVE chamar a IA, NÃO DEVE mandar nada à Meta e NÃO DEVE aparecer no histórico.
- **FR-029**: A falha do teste diário DEVE virar um incidente da vigia, com aviso quando quebra e quando volta.

**Gerais**

- **FR-030**: Toda gravação nova desta spec (lembrete, conclusão, lançamento, desfazer, mover captura, captura de arquivo)
  DEVE passar pelos botões *Gravar* e *Cancelar*, com resumo montado pelo plug-in e não pela IA.
- **FR-031**: O plug-in do WhatsApp DEVE continuar abaixo de 256 MB de memória, e a VPS, com pelo menos 256 MB livres.

### Key Entities

- **Lembrete**: a tarefa do hub com data, horário e situação do envio (pendente, enviado, adiado para o resumo).
- **Aviso**: a mensagem que o hub manda sem ser perguntado (lembrete, tarefas do dia, orçamento, teto de IA). Ela tem
  tipo, chave para não repetir (por exemplo, "orçamento Alimentação 80% novembro"), hora prevista e situação.
- **Lançamento do bot**: o lançamento nas Finanças marcado como vindo do WhatsApp, com a hora de criação, para o desfazer
  e para a checagem de repetido.
- **Mensagem guardada**: a mensagem da conversa, com o id que a Meta manda, para a citação servir de contexto.
- **Medida**: o tempo de resposta, o uso de IA com o custo, os erros da Meta e a janela de cada envio, para a tela.
- **Teste diário**: o resultado de cada rodada (passou ou falhou, quando, em que etapa).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 95% dos lembretes chegam em até 1 minuto da hora marcada, fora do silêncio, e nenhum chega duas vezes.
- **SC-002**: Um pedido de lembrete ou de gasto vai da mensagem do dono à confirmação em até 15 segundos (até 25 com foto).
- **SC-003**: Em 10 comprovantes legíveis de teste, o valor sugerido está certo em pelo menos 9.
- **SC-004**: Nenhuma gravação desta spec acontece sem o toque em *Gravar*, conferido por teste em cada uma.
- **SC-005**: Fora da janela, nenhum aviso se perde: ou sai pelo modelo, ou sai na próxima mensagem do dono.
- **SC-006**: Nada é mandado entre 22h e 7h, exceto a resposta a uma mensagem do próprio dono.
- **SC-007**: O teste diário detecta um webhook quebrado no mesmo dia, e a vigia avisa uma vez.
- **SC-008**: O plug-in do WhatsApp fica abaixo de 256 MB em uso normal, e o custo de IA do mês aparece na tela com erro de
  até 20% em relação ao do provedor.

## Assumptions

- **Horários**: fuso de Brasília para tudo. O silêncio vai das 22h às 7h, e o aviso das tarefas do dia sai às 18h. O
  lembrete sem hora fica para as 9h. Os três horários podem ser trocados depois por configuração.
- **Modelo da Meta**: um modelo de Utilidade novo só diz "você tem um aviso do hub às {hora}; responda para ver". Texto
  livre do dono no modelo foi classificado como Marketing na 041, por isso o texto não vai nele. O modelo e a forma de
  pagamento ficam com o dono. Até lá vale o FR-008.
- **Tarefas com horário**: hoje a tarefa tem só a data. Entra um horário opcional de lembrete, que as telas e o app
  Android ignoram até mostrarem.
- **Finanças**: a escrita nova é uma ferramenta do próprio plug-in de Finanças para "lançamento manual", que já existe na
  tela. O desfazer só alcança o que o bot criou.
- **Leitura de imagem e PDF**: pelo mesmo provedor de IA do hub, com um modelo que aceite imagem, como o áudio da 042. O
  texto de PDF com texto embutido é tirado sem IA, e só PDF escaneado vai à IA.
- **Custo estimado**: vem do que o provedor informa por chamada. Sem isso, vem dos tokens vezes um preço configurado. O
  câmbio para reais também é configurado.
- **Teste diário**: roda na vigia, de madrugada, com uma mensagem marcada como teste e assinada com o segredo do app. O
  plug-in reconhece a marca e responde só para o registro.
- **Fora do escopo**: notas e arquivos do WhatsApp que não sejam foto, PDF ou áudio; outras pessoas além do dono; lembrete
  que se repete (toda segunda, todo mês); escrita em contas, metas e faturas.
