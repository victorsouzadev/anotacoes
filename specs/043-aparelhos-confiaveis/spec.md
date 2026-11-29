# Feature Specification: Aparelhos confiáveis

**Feature Branch**: `043-aparelhos-confiaveis` (sem branch própria)

**Created**: 2026-11-29

**Status**: Implementado no núcleo e na web; apps Android adotam depois

**Input**: "Quero melhorar a autenticação, quando acessado do meu celular ou computador quero que seja como um token." Hoje a sessão vale 30 dias sem uso e uma detecção de reuso derruba todas as sessões da conta; nos dois casos o aparelho volta a pedir e-mail e senha. O pedido é que cada aparelho meu passe a ser, ele mesmo, a credencial: entro com senha uma vez e o aparelho fica autorizado até eu revogar.

## Clarifications

### Session 2026-11-29

- Q: O que muda no acesso pelo celular e pelo computador? → A: Aparelho confiável. Senha uma única vez por aparelho; ele recebe um token próprio de longa duração e não pede senha de novo. Uma tela lista os aparelhos e permite revogar cada um.
- Q: Onde vale? → A: Na web do hub (navegador do celular e do computador) e nos apps Android (Tarefas, Dieta, Treino). Os apps ficam em outros repositórios e adotam depois; o núcleo já nasce servindo os dois.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Entrar uma vez e o aparelho não pedir senha de novo (Priority: P1)

A pessoa entra com e-mail e senha no celular ou no computador. A partir daí o aparelho está autorizado: ela abre o hub semanas ou meses depois e já está dentro, em qualquer ferramenta.

**Why this priority**: É o pedido. Sem isso o resto (lista, revogação) não tem o que gerenciar.

**Independent Test**: Entrar num aparelho, simular 60 dias sem uso e abrir o hub: a tela inicial carrega sem pedir senha.

**Acceptance Scenarios**:

1. **Given** um aparelho onde a pessoa entrou com senha, **When** ela volta depois de mais de 30 dias sem abrir o hub, **Then** entra direto, sem tela de login.
2. **Given** um aparelho autorizado cuja sessão foi derrubada (expirou ou caiu por detecção de reuso), **When** a pessoa abre o hub, **Then** a sessão é refeita sozinha com a credencial do aparelho.
3. **Given** duas abas do hub abertas no mesmo navegador, **When** as duas renovam a sessão ao mesmo tempo, **Then** nenhuma é deslogada.
4. **Given** um aparelho autorizado, **When** a pessoa clica em "Sair", **Then** a autorização daquele aparelho acaba e o próximo acesso pede senha.

---

### User Story 2 - Ver e revogar meus aparelhos (Priority: P1)

Em Configurações, a pessoa vê os aparelhos autorizados da conta: nome, tipo (navegador ou app), quando foi autorizado e o último uso, com o aparelho atual marcado. Ela pode renomear, revogar um aparelho ou revogar todos os outros de uma vez.

**Why this priority**: Uma credencial que não expira só é aceitável se dá para ver e cortar. Perdi o celular: revogo e ele para de entrar.

**Independent Test**: Autorizar dois aparelhos, revogar um pela tela do outro e confirmar que o revogado volta para o login em até 15 minutos e não entra mais sem senha.

**Acceptance Scenarios**:

1. **Given** dois aparelhos autorizados, **When** a pessoa abre a lista, **Then** vê os dois, com o atual identificado e o último uso de cada um.
2. **Given** um aparelho revogado, **When** ele tenta refazer a sessão, **Then** é recusado e cai na tela de login.
3. **Given** vários aparelhos, **When** a pessoa escolhe "Revogar todos os outros", **Then** só o aparelho atual continua autorizado.
4. **Given** um aparelho na lista, **When** a pessoa muda o nome, **Then** o nome novo aparece na lista em todos os aparelhos.
5. **Given** a conta A, **When** tenta listar ou revogar aparelho da conta B, **Then** não vê nem altera nada.

---

### User Story 3 - Apps Android usam a mesma credencial (Priority: P2)

Os apps Android autorizam o aparelho no primeiro login e passam a refazer a sessão sozinhos. Aparecem na mesma lista, como tipo "app", com o nome do app e do aparelho.

**Why this priority**: Os apps moram em outros repositórios e são atualizados depois; a web entrega o valor sozinha. O núcleo precisa estar pronto para eles desde já.

**Independent Test**: Com um cliente que não é o navegador, entrar pedindo a credencial de aparelho, descartar a sessão e refazê-la só com a credencial.

**Acceptance Scenarios**:

1. **Given** um app atualizado, **When** a pessoa entra com senha, **Then** o app aparece na lista de aparelhos como "app".
2. **Given** um app na versão antiga, já instalado, **When** a pessoa o usa depois desta mudança, **Then** ele entra e sincroniza como antes, sem credencial de aparelho.

---

### Edge Cases

- Credencial de aparelho copiada e usada de outro lugar: funciona até ser revogada (é o risco de qualquer token de longa duração); o último uso na lista ajuda a perceber, e revogar corta na hora.
- Aparelho revogado com sessão ainda aberta: continua até o token de acesso atual vencer (no máximo 15 minutos) e então volta ao login.
- Dados do navegador apagados: a credencial some com eles; a pessoa entra com senha de novo e o aparelho antigo fica na lista até ser revogado ou até ficar 1 ano sem uso.
- Aparelho sem uso por 1 ano: a autorização vence sozinha e sai da lista.
- Linha de aparelho gravada direto no banco, por fora do núcleo: ignorada, como as demais linhas de autenticação (spec 030).
- Muitas tentativas de refazer a sessão com credencial inválida: mesmo limite de tentativas do login.
- Programa desktop (um usuário local, sem senha): não usa aparelhos confiáveis; segue como está.
- Cadastro novo: o aparelho onde a conta foi criada já fica autorizado.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Ao entrar com e-mail e senha (ou criar a conta), o cliente MUST poder pedir a autorização do aparelho e receber uma credencial de aparelho, exibida uma única vez, junto com a sessão.
- **FR-002**: O núcleo MUST refazer a sessão a partir de uma credencial de aparelho válida, sem senha, quantas vezes for preciso.
- **FR-003**: A credencial de aparelho MUST NOT expirar por tempo de calendário enquanto for usada; MUST vencer após 1 ano sem uso.
- **FR-004**: A credencial MUST ser guardada no servidor só como hash, com o selo do núcleo (spec 030); linha sem selo válido MUST ser ignorada.
- **FR-005**: A detecção de reuso da sessão MUST continuar derrubando as sessões da conta, e MUST NOT revogar os aparelhos autorizados: o aparelho legítimo se recupera sozinho.
- **FR-006**: A pessoa MUST ver a lista dos próprios aparelhos autorizados com nome, tipo, data da autorização, último uso e a marca do aparelho atual.
- **FR-007**: A pessoa MUST poder renomear um aparelho, revogar um aparelho e revogar todos os outros de uma vez.
- **FR-008**: Um aparelho revogado MUST NOT conseguir refazer a sessão, e as sessões abertas a partir dele MUST ser encerradas na revogação.
- **FR-009**: "Sair" num aparelho MUST revogar a autorização daquele aparelho.
- **FR-010**: O aparelho MUST receber um nome inicial legível, deduzido do cliente (por exemplo, "Chrome no Android", "Firefox no Windows", "Tarefas no Pixel 8"), que a pessoa pode trocar.
- **FR-011**: A web do hub MUST autorizar o aparelho em todo login e refazer a sessão com a credencial antes de mandar a pessoa para a tela de login.
- **FR-012**: Clientes que não pedem a credencial de aparelho (apps já instalados) MUST continuar funcionando exatamente como hoje.
- **FR-013**: O ponto de refazer a sessão por aparelho MUST ter o mesmo limite de tentativas do login, e uma conta só MUST enxergar e alterar os próprios aparelhos.
- **FR-014**: Uma conta MUST ter no máximo 20 aparelhos autorizados; ao passar disso, o menos usado recentemente é revogado.

### Key Entities

- **Aparelho confiável**: dono (usuário), nome, tipo (navegador ou app), hash da credencial, autorizado em, último uso, revogado em, selo do núcleo.
- **Sessão** (já existe: refresh token): passa a saber de qual aparelho nasceu, quando nasceu de um, para ser encerrada junto com ele.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Num aparelho autorizado, a pessoa digita a senha uma única vez; zero pedidos de senha depois disso em uso normal, mesmo após 60 dias parado.
- **SC-002**: Um aparelho revogado perde o acesso em no máximo 15 minutos e não volta sem senha.
- **SC-003**: Revogar um aparelho perdido leva menos de 30 segundos a partir da tela de Configurações.
- **SC-004**: Zero novos logins pedidos aos apps Android já instalados na virada.
- **SC-005**: Nenhuma escrita direta no banco cria um aparelho que consiga entrar (teste automatizado).

## Assumptions

- A credencial de aparelho fica onde o cliente já guarda a sessão hoje (armazenamento do navegador; armazenamento do app no Android). Vale o limite conhecido da spec 030: as telas dos plug-ins rodam no mesmo domínio e conseguem ler esse armazenamento. Por ser de longa duração, a credencial aumenta o custo de um vazamento; a lista com último uso e a revogação são a contrapartida.
- A troca de senha ainda não existe no hub. Quando existir, MUST revogar todos os aparelhos; fica registrado aqui e fora desta entrega.
- Os apps Android (hub-tarefas, hub-dieta, treino-corrida) adotam a credencial em entregas próprias, nos repositórios deles; esta spec entrega o núcleo, a web e o contrato para os apps.
- Os plug-ins não mudam: continuam recebendo o token do hub e trocando por token de plug-in (spec 030).
- Passkey/biometria e exigir aparelho autorizado como segundo fator ficam fora; podem vir depois sobre a mesma lista de aparelhos.
