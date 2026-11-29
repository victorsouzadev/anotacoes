# Feature Specification: Assistente do hub no WhatsApp e avisos do servidor

**Feature Branch**: na branch da sessão (`spec/041-assistente-whatsapp`)

**Created**: 2026-11-28

**Status**: Draft

**Input**: "especificar o chatbot". O dono quer receber no WhatsApp os avisos de falha do servidor e conversar com o hub
por lá. A conta na Meta já está pronta (app `hub-avisos` no portfólio "Victor Souza Hub", número de teste, o WhatsApp do
dono confirmado como destino, usuário de sistema com token permanente que só envia mensagens). Na mesma tarde, o hub ficou
fora do ar por minutos durante um build e ninguém foi avisado; a cópia externa do backup falhou em 26/11 e o
`viihmimos-web` ficou "unhealthy" por 4 dias, também sem aviso.

## Clarifications

### Session 2026-11-28

- Q: As respostas podem trazer valores de Finanças no WhatsApp, que passa pela Meta? → A: Sim, valores completos (gastos por categoria, saldos, metas e transações), só para o número do dono.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Saber pelo WhatsApp quando o servidor tem problema (Priority: P1)

Quando algo quebra no servidor (hub fora do ar, ferramenta parada ou reiniciando sem parar, disco quase cheio, memória
no fim, backup ou cópia externa com falha), o dono recebe uma mensagem no WhatsApp dizendo o que quebrou e desde quando.
Quando o problema acaba, recebe uma segunda mensagem dizendo que voltou e quanto tempo durou. Nada se repete no meio.

**Why this priority**: Resolve o problema real de hoje (falhas que ninguém viu por horas ou dias) e não depende da conversa.

**Independent Test**: Com o hub parado de propósito por 15 minutos, chega uma mensagem de "fora do ar" em até 10 minutos e
uma de "voltou" em até 10 minutos depois que ele volta, e nenhuma outra.

**Acceptance Scenarios**:

1. **Given** o servidor saudável, **When** o hub para de responder em duas conferências seguidas, **Then** o dono recebe um aviso com o problema e a hora em que começou.
2. **Given** um aviso já enviado para um problema, **When** as conferências seguintes continuam vendo o mesmo problema, **Then** nenhum aviso novo sai para ele.
3. **Given** um problema avisado, **When** ele deixa de existir, **Then** o dono recebe uma única mensagem de recuperação com a duração.
4. **Given** um problema que dura mais de 24 horas, **When** completa 24 horas, **Then** sai um único lembrete, e no máximo um por dia depois disso.
5. **Given** vários problemas no mesmo instante, **When** a conferência os encontra, **Then** saem numa só mensagem, não uma por problema.
6. **Given** que o WhatsApp não aceita o envio, **When** o aviso falha, **Then** ele fica registrado como pendente e aparece no hub, e é tentado de novo na conferência seguinte.

---

### User Story 2 - Perguntar ao hub pelo WhatsApp (Priority: P2)

O dono manda uma pergunta no WhatsApp ("o servidor está bem?", "o que tenho para hoje?", "quanto gastei em novembro?",
"o que anotei sobre o contador?") e recebe a resposta na mesma conversa, com os dados das ferramentas do hub. Depois de um
aviso, pode responder "detalhes" e receber o que a vigia viu.

**Why this priority**: É o valor do assistente, mas só lê; vem depois dos avisos porque depende da mesma conta e é maior.

**Independent Test**: Do celular do dono, "o servidor está bem?" devolve o estado atual em até 30 segundos; do celular de
outra pessoa (outro destino de teste), a mesma pergunta não recebe resposta.

**Acceptance Scenarios**:

1. **Given** uma mensagem do número do dono, **When** ele pergunta algo que uma ferramenta do hub responde, **Then** recebe a resposta com os dados dessa ferramenta.
2. **Given** uma mensagem de qualquer outro número, **When** ela chega, **Then** não recebe resposta nenhuma e fica só registrada.
3. **Given** uma chamada que não veio da Meta (assinatura inválida), **When** chega ao hub, **Then** é recusada e não é processada.
4. **Given** que a IA não está configurada ou não responde, **When** o dono manda "status", "ajuda" ou "anota <texto>", **Then** esses comandos simples funcionam mesmo assim, e o resto recebe a explicação de que a IA está fora.
5. **Given** um aviso recebido, **When** o dono responde "detalhes", **Then** recebe os dados do incidente (o que, desde quando, últimas conferências).

---

### User Story 3 - Anotar e criar pelo WhatsApp, com confirmação (Priority: P3)

O dono pede ações que gravam ("anota: ligar pro contador amanhã", "cria a tarefa revisar o orçamento"). O hub diz
exatamente o que vai gravar e onde, e só grava depois de um "SIM" do dono.

**Why this priority**: Grava dados; vem por último e reaproveita a conversa da US2.

**Independent Test**: "anota: teste do whatsapp" seguido de "SIM" cria a nota na Inbox do Cérebro; sem o "SIM" em 10
minutos, nada é gravado.

**Acceptance Scenarios**:

1. **Given** um pedido que grava, **When** o hub entende o pedido, **Then** responde com o resumo do que vai gravar e onde, e pede "SIM".
2. **Given** a confirmação pedida, **When** o dono responde "SIM" em até 10 minutos, **Then** grava uma única vez e responde com o resultado.
3. **Given** a confirmação pedida, **When** passam 10 minutos ou o dono responde outra coisa, **Then** nada é gravado e o hub avisa que cancelou.
4. **Given** um "SIM" repetido ou atrasado, **When** chega, **Then** não grava de novo.
5. **Given** um pedido para apagar, mexer no servidor ou fazer pagamento, **When** chega pelo WhatsApp, **Then** é recusado com a explicação de que isso só se faz pelo hub.

---

### Edge Cases

- Problema que aparece e some em minutos (oscilação): só vira aviso depois de duas conferências seguidas; a recuperação também.
- Muitas quedas no mesmo dia: depois de 20 avisos em 24 horas, os seguintes viram um resumo único ao fim do período.
- O próprio hub fora do ar: a vigia continua conferindo e avisando, porque não depende do hub para funcionar.
- O WhatsApp ou a Meta fora do ar: os avisos ficam pendentes e saem quando o envio volta, sem duplicar.
- Fora da janela de 24 horas (o dono não escreveu no último dia): o aviso sai pelo modelo aprovado; dentro da janela, como texto livre.
- O modelo ainda não aprovado ou rejeitado pela Meta: o aviso fica pendente e aparece no hub; nada é perdido.
- O token da Meta revogado ou vencido: a vigia registra a falha de envio e o hub mostra o problema.
- Mensagem com foto, áudio ou documento: o hub responde que, por enquanto, entende só texto.
- Mensagens fora de ordem ou repetidas pela Meta: cada mensagem é tratada uma única vez.
- A Anotação (relatos sensíveis do mestrado) nunca é lida nem gravada pelo WhatsApp.
- Pergunta sem relação com o hub ("me conta uma piada"): o assistente responde que só trata das ferramentas do hub.

## Requirements *(mandatory)*

### Functional Requirements

**Avisos (US1)**

- **FR-001**: A vigia MUST conferir, a cada 5 minutos: o hub responde; nenhuma ferramenta está parada, "unhealthy" ou reiniciando; disco abaixo de 85%; memória livre acima do mínimo e swap não cheio com a memória apertada (swap cheio de páginas paradas, com memória sobrando, não é falha); último backup local com menos de 36 horas e sem erro; última cópia externa sem erro.
- **FR-002**: Um problema MUST virar incidente só depois de aparecer em duas conferências seguidas, e MUST se encerrar só depois de sumir em duas conferências seguidas.
- **FR-003**: Cada incidente MUST gerar exatamente um aviso ao começar e um ao terminar, mais um lembrete a cada 24 horas enquanto durar.
- **FR-004**: Problemas que começam juntos MUST sair numa só mensagem.
- **FR-005**: A vigia MUST funcionar com o hub fora do ar e não pode depender dele para avisar.
- **FR-006**: Envio que falha MUST ficar pendente, ser tentado de novo na conferência seguinte e aparecer no hub enquanto pendente.
- **FR-007**: Fora da janela de 24 horas, o aviso MUST usar o modelo aprovado pela Meta; dentro dela, MAY usar texto livre.
- **FR-008**: MUST haver um teto de 20 avisos por 24 horas; acima disso, os avisos viram um resumo único.

**Conversa (US2 e US3)**

- **FR-009**: O hub MUST aceitar mensagens só de chamadas com assinatura válida da Meta, e MUST responder só ao número do dono.
- **FR-010**: Mensagens de outros números MUST ser ignoradas sem resposta e registradas.
- **FR-011**: Cada mensagem recebida MUST ser processada uma única vez, mesmo se a Meta a entregar repetida.
- **FR-012**: O assistente MUST responder usando as ferramentas do hub: estado do servidor, Tarefas, Finanças e Segundo Cérebro (busca e Inbox). A Anotação fica de fora.
- **FR-013**: Os comandos "status", "ajuda", "detalhes" e "anota <texto>" MUST funcionar sem IA (Princípio IV).
- **FR-014**: Ações que gravam MUST mostrar o resumo do que será gravado e esperar um "SIM" em até 10 minutos; a confirmação vale uma vez.
- **FR-015**: Apagar, mexer no servidor, mudar configurações e pagamentos MUST ser recusados pelo WhatsApp.
- **FR-016**: Perguntas fora do hub MUST receber a resposta de que o assistente só trata das ferramentas do hub.
- **FR-017**: Segredos (tokens, senhas, chaves) MUST nunca aparecer em mensagens, respostas, registros ou no histórico.
- **FR-018**: O hub MUST guardar o histórico da conversa por 30 dias, para contexto e conferência, e apagar o que for mais antigo.
- **FR-019**: As respostas MAY trazer os valores completos de Finanças (gastos por categoria, saldos, metas, transações), só para o número do dono; os valores passam pela Meta, risco aceito pelo dono.

**Operação**

- **FR-020**: O dono MUST ver no hub os incidentes abertos, os avisos pendentes e o estado da conta do WhatsApp (envio funcionando, modelo aprovado, janela aberta até quando).
- **FR-021**: O assistente e a vigia MUST caber no limite de memória por plug-in, sem aumentar o uso do servidor de forma perceptível.

### Key Entities *(include if feature involves data)*

- **Incidente**: um problema detectado pela vigia: tipo, alvo (ferramenta, disco, backup…), início, fim, conferências vistas, avisos enviados.
- **Aviso**: mensagem de começo, fim, lembrete ou resumo: incidentes cobertos, forma (modelo ou texto livre), situação (enviado, pendente, falhou), horário.
- **Mensagem da conversa**: recebida ou enviada, número de origem, texto, horário, identificador da Meta (para não repetir).
- **Confirmação pendente**: ação que grava, resumo mostrado ao dono, validade de 10 minutos, usada ou não.
- **Janela de atendimento**: até quando o dono pode receber texto livre (24 horas depois da última mensagem dele).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um problema que dura 15 minutos gera o aviso em até 10 minutos do início e a recuperação em até 10 minutos do fim.
- **SC-002**: Zero avisos duplicados por incidente numa semana de uso.
- **SC-003**: Uma oscilação que some antes da segunda conferência não gera aviso nenhum.
- **SC-004**: 95% das perguntas do dono recebem resposta em até 30 segundos.
- **SC-005**: Zero respostas a números que não são do dono, conferido no registro.
- **SC-006**: Zero gravações sem "SIM", e nenhuma gravação repetida pelo mesmo "SIM".
- **SC-007**: Num mês normal, o custo com a Meta fica abaixo de R$ 5 (avisos pelo modelo de Utilidade; conversas dentro da franquia de 1.000 mensagens).
- **SC-008**: Zero segredos encontrados em mensagens, respostas, registros e histórico numa varredura.

## Assumptions

- A conta da Meta já está pronta; o token permanente, o ID do número, o destino e o nome do modelo ficam na configuração do servidor, fora do git.
- Começa com o número de teste da Meta (até 5 destinos, aparece como "Test Number"). Um número próprio (outro chip, fora do app do WhatsApp) fica para depois, sem mudar esta spec.
- O modelo dos avisos é de Utilidade, pela biblioteca da Meta ou aprovado depois de ajuste; se a Meta só aceitar Marketing, o custo por aviso sobe de cerca de R$ 0,035 para R$ 0,32 e o dono decide.
- Preços de referência (novembro/2026, Brasil): Utilidade R$ 0,035 e Marketing R$ 0,32 por mensagem entregue; 1.000 mensagens de atendimento por mês grátis por número.
- A IA é a do núcleo, com a chave e o provedor que o dono já configurou; o custo dela é o de sempre.
- Risco aceito pelo dono: a Meta restringe assistentes de IA "de uso geral" no WhatsApp Business. O assistente só trata das ferramentas do hub e só fala com o dono, o que reduz o risco, mas não o elimina; se a Meta bloquear o app, os avisos e a conversa param e o resto do hub segue.
- Sem horário de silêncio na primeira versão: os avisos saem a qualquer hora.
- A vigia roda no servidor, fora do hub, para avisar quando o hub cai; a conversa é um plug-in novo do hub, com login, banco e deploy de sempre (Princípio I).
- Os limites (85% de disco, memória mínima, 36 horas de backup, 20 avisos por dia, 10 minutos de confirmação, 30 dias de histórico) podem ser ajustados no plano.
