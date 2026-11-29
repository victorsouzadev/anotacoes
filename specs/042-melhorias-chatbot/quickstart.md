# Quickstart: validar a 042

## Pré-requisitos

- A 041 no ar: número `+55 94 8400-5436`, app inscrito na conta de mensagens, IA configurada no hub.
- `WHATSAPP_IA_TETO` opcional em `data/plugins/env/whatsapp.env`. O padrão é 200.

## Testes automáticos

```bash
dotnet test tests/Plugin.Tests                                         # hub-whatsapp
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 dotnet test tests/Plugin.Tests
```

No `hub-tarefas`, a suíte dele cobre o [contrato do `tarefas_criar`](contracts/tarefas-criar.md).

## Validação no celular do dono

| Passo | Esperado | Requisito |
|---|---|---|
| Mandar `status` | Fica "lida" e com "digitando…" em até 2 s, e a resposta chega | FR-001, SC-001 |
| `anota teste 042` | Mensagem com os botões *Gravar* e *Cancelar*. *Gravar* grava uma vez, e um segundo toque responde "já foi usada" | FR-002, FR-003, SC-002 |
| `anota outro` e tocar em *Cancelar* | "Cancelei: …", nada gravado | FR-003 |
| "o que anotei sobre teste 042?" | Traz o conteúdo da nota (busca e leitura) | FR-006, SC-004 |
| `oi` | Resposta em até 4 s | FR-008, SC-005 |
| Áudio dizendo "status" | "🎙️ Entendi: status" e o status | FR-011 |
| "cria tarefa comprar pão amanhã" e *Gravar* | A tarefa aparece no app de Tarefas com a data de amanhã | FR-013, SC-008 |
| `resumo liga`, mandar uma mensagem à noite e esperar as 7h | O resumo chega às 7h | FR-014, FR-015 |
| `resumo` sem ter falado na véspera | "não saiu: janela fechada" | FR-015 |

## Teto

Com `WHATSAPP_IA_TETO=3` no `.env` e o plug-in recriado, a quarta pergunta do dia recebe o aviso do teto, e `status`
continua respondendo (FR-009, SC-006). Depois, volte o teto ao normal.

## Segredos

Repetir a varredura da T026 da 041 no banco e no log depois da validação, incluindo uma transcrição de áudio.
