# Contrato: mudanças na conversa (plug-in `whatsapp`)

Complementa o [contrato da 041](../../041-assistente-whatsapp/contracts/conversa.md).

## Ordem de tratamento de uma mensagem do dono

0. **Novo**: marcar como lida e mostrar "digitando…" (FR-001).
1. **Áudio** (novo): baixar, transcrever e seguir como texto. A resposta começa com "🎙️ Entendi: <texto>". Sem
   transcrição, a resposta é "Não consegui ouvir o áudio agora; mande por texto." Outros tipos de mídia continuam com
   "Por enquanto eu só entendo texto e voz."
2. **Botão** (novo):
   - `conf:<id>:gravar` executa a confirmação `<id>`, se ela ainda estiver aberta. Senão, a resposta é "venceu ou já foi usada".
   - `conf:<id>:cancelar` cancela só a `<id>`, com a resposta "Cancelei: <resumo>."
3. **Confirmação aberta** (041): SIM executa a mais recente no prazo; "não" ou "cancela" cancela a mais recente. As duas
   respostas lembram a próxima que ainda espera ("Ainda espera sua resposta: <resumo>.").
   - **Mudou em 2026-11-29** (correção depois da 044): outra mensagem **não** cancela mais a confirmação aberta. Na VPS,
     dois áudios seguidos fizeram o segundo cancelar o primeiro, e o Gravar dele respondeu "venceu". Agora cada
     confirmação vale pelos próprios botões até vencer. Um pedido novo sobre o mesmo item (mesma ferramenta e mesmo
     título, id ou descrição) é correção e troca o anterior: "Troquei o pedido anterior (<resumo>) por este."
   - No histórico que vai à IA, os textos de confirmação do hub viram registros neutros ("[o hub pediu confirmação…]",
     "[gravado…]", "[cancelado…]"), para a IA não imitar a frase "Vou gravar…" sem chamar a ferramenta.
   - Texto da IA que promete gravar sem chamar a ferramenta ("vou agendar", "agendei"…) ganha uma segunda rodada pedindo a
     chamada; sem ela, a trava responde que nada foi gravado.
4. **Comandos sem IA**: os da 041 e os novos abaixo.
5. **Com IA**: o laço de ferramentas ([ia-ferramentas.md](ia-ferramentas.md)), com o teto diário.

## Comandos novos

| Comando | Resposta |
|---|---|
| `resumo` | "Resumo da manhã: ligado (7h)" ou "desligado", e o último envio ou o motivo de não ter saído |
| `resumo liga` | Liga e explica que só sai com a janela de 24 h aberta (mande qualquer mensagem depois das 7h da véspera) |
| `resumo desliga` | Desliga |

A `ajuda` passa a listar `resumo` e a mencionar os áudios e os botões.

## Confirmação

O texto da confirmação passa a ser "Vou gravar <resumo>. Toque em *Gravar* ou responda *SIM* em até 10 minutos.", com os
botões *Gravar* e *Cancelar*. Para tarefas, o resumo é `tarefa "<título>"`, mais ` para <dd/mm>` quando há data.

## Resumo da manhã

Às 7h (horário de Brasília), ligado e com a janela aberta, sai um texto montado pelo laço com o pedido fixo: "Monte o
resumo da manhã: tarefas de hoje, gastos de ontem e avisos abertos do servidor. Se não houver nada, diga em uma linha
que está tudo em ordem." Com a IA fora ou o teto atingido, sai só o `status` da vigia.
