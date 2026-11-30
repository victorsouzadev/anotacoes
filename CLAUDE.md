# notas-vps — instruções para o Claude

Leia `README.md` (visão geral, stack, estrutura) e `.specify/memory/constitution.md`
(princípios do projeto) antes de mudanças grandes.

## Spec Kit (desenvolvimento guiado por spec)

Este repositório usa o [Spec Kit](https://github.com/github/spec-kit). Para feature nova ou
mudança relevante, siga as skills nesta ordem:

1. `/speckit-specify <descrição>` — cria `specs/NNN-feature/spec.md` (o quê e por quê)
2. `/speckit-clarify` (opcional) — tira ambiguidades da spec
3. `/speckit-plan <stack/restrições>` — `plan.md`, `research.md`, `data-model.md`, `contracts/`
4. `/speckit-tasks` — `tasks.md` em ordem de dependência
5. `/speckit-analyze` (opcional) — consistência entre spec, plano e tarefas
6. `/speckit-implement` — executa as tarefas

As specs 001–014 em `specs/` são retroativas (o que já existe, por ferramenta), as 015–028 já foram
implementadas e as 029–035 planejam a divisão em núcleo + plug-ins com banco compartilhado , a 036 a cópia do backup fora da VPS, que vem antes delas, a 037 tira as migrações do núcleo, a 043 traz os aparelhos confiáveis no login, a 044 a segunda rodada do WhatsApp e a 045 a terceira (ver a ordem
em `specs/README.md`). A base das 029 a 032 (login ES256 com JWKS e selo, registro de plug-ins pelo
`plugins.lock`, banco compartilhado, SDK e `@grafite/ui` em `pacotes/`) já está no código; as extrações (033 a 035)
seguem a receita do `DEPLOY.md` ("Núcleo e plug-ins"). Leia a spec da
ferramenta antes de mudá-la. Correções pequenas não precisam de spec. O Spec Kit **não cria branch** aqui: trabalhe na
branch da sessão. A feature ativa fica em `.specify/feature.json` (local, fora do git).

## Idioma

Tudo em português do Brasil: specs, planos, tarefas, checklists, interface, documentação e
mensagens de commit (`<Ferramenta>: <o que mudou>`). Os templates do Spec Kit estão em inglês;
preencha as seções em pt-BR mantendo os títulos que os scripts procuram.
