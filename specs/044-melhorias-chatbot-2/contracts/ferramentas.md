# Ferramentas MCP novas e a lista do WhatsApp

Todas exigem o token do dono (OAuth do núcleo ou `hub_…` de Conexões) e só tocam os dados do usuário do token.

## hub-tarefas

| Ferramenta | Tipo | Entrada | Saída |
|---|---|---|---|
| `tarefas_criar` | gravação | `titulo`, `data?` (aaaa-mm-dd), **`hora?` (HH:mm)** | "Criada: <título> (id …)" |
| `tarefas_editar` | gravação | `id`, `titulo_atual`, `novo_titulo?`, `data?`, `concluida?`, **`hora?` (HH:mm ou "sem")** | "Alterada: …" |
| `tarefas_lembretes` | leitura | `ate?` (data e hora UTC ISO; padrão agora) | linhas `id · título · data · hora`, só abertas, com lembrete devido e até 7 dias para trás |
| `tarefas_do_dia` | leitura | `data?` (padrão hoje em Brasília) | linhas `id · título`, abertas, com vencimento no dia |

`hora` sem `data` é recusado ("o lembrete precisa de data"). `hora` fora de 00:00–23:59 é recusado.

## hub-financas

| Ferramenta | Tipo | Entrada | Saída |
|---|---|---|---|
| `financas_lancar` | gravação | `valor` (número > 0, reais), `descricao`, `categoria` (enum), `data?` (padrão hoje), `estabelecimento?`, `operacao` (id da confirmação) | "Lançado: R$ 42,90 em Alimentação (id …)"; repetido pelo mesmo `operacao` devolve o mesmo id |
| `financas_desfazer_lancamento` | gravação | `id` | "Apagado: …", ou recusa se não for do WhatsApp, for de outro usuário ou tiver mais de 10 min |
| `financas_ultimo_lancamento_bot` | leitura | — | o mais recente de origem `whatsapp` nos últimos 10 min, ou "nenhum" |
| `financas_orcamento_mes` | leitura | `ano?`, `mes?` | por categoria: orçado, gasto, percentual (sem orçamento: "sem orçamento no mês") |

Categorias: `Alimentacao`, `Transporte`, `Moradia`, `Saude`, `Educacao`, `Lazer`, `Compras`, `ContasServicos`,
`Investimentos`, `Outros` (`Salario` não vale para despesa).

## hub-cerebro

| Ferramenta | Tipo | Entrada | Saída |
|---|---|---|---|
| `capture_file` | gravação | `file_name`, `mime` (imagem ou `application/pdf`), `content_base64` (até 10 MB), `note?` | "Capturado: <caminho na Inbox>" |

## Lista do WhatsApp (`Permitidas`)

- **Leitura**: as de antes, mais `tarefas.tarefas_lembretes`, `tarefas.tarefas_do_dia`, `financas.*` com
  `ReadOnly = true`, e `cerebro.list_inbox` (já existia).
- **Gravação** (sempre com os botões, resumo montado pelo plug-in):
  - `cerebro.capture`;
  - `cerebro.capture_file`;
  - `cerebro.process_inbox_item`;
  - `tarefas.tarefas_criar`;
  - `tarefas.tarefas_editar`;
  - `financas.financas_lancar`;
  - `financas.financas_desfazer_lancamento`.
- **Locais**: `servidor.estado` (de antes) e `whatsapp.escolher` (lista interativa, não grava).
- Ferramenta de `financas` com `ReadOnly = false` que não está na gravação **não aparece** para a IA.

## Resumos da confirmação

| Ferramenta | Resumo |
|---|---|
| `tarefas_criar` com `hora` | `lembrete <dia> (<dd/MM>) às <HH:mm>: "<título>"` |
| `tarefas_editar` com `concluida: true` | `concluir a tarefa "<título>"` |
| `financas_lancar` | `lançar R$ <valor> em <Categoria> (<estabelecimento>), <data>` |
| `financas_desfazer_lancamento` | `apagar o lançamento de R$ <valor> em <Categoria> feito há <n> min` |
| `cerebro.process_inbox_item` | `mover "<item>" para <pasta>` (ou `arquivar "<item>"`) |
| `cerebro.capture_file` | `guardar <foto/PDF> "<nome>" na Inbox do Segundo Cérebro` |
