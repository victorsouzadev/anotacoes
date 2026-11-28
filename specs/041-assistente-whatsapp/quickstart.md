# Quickstart: validar a 041

## Pré-requisitos (dono)

1. **Modelo `aviso_servidor` aprovado como Utilidade**, em pt_BR, com uma variável no corpo. Texto proposto em
   [research.md](research.md) (R4).
2. **`data/plugins/env/whatsapp.env` na VPS**, com permissão 600 e as variáveis de R5. O token, o App Secret e o token de
   verificação são colados pelo dono com `read -rs`. O `WHATSAPP_NUMERO_ID`, o `WHATSAPP_DESTINO` e o `WHATSAPP_MODELO`
   saem do `.env` do núcleo e vão para esse arquivo.
3. **`HUB_WHATSAPP_DONO=<e-mail do dono>`** no `.env` do núcleo (só na entrega 2).
4. **Webhook na Meta** (só na entrega 2), em App → WhatsApp → Configuração:
   - URL: `https://cerebro.vsitefy.com.br/whatsapp/webhook`;
   - token: o valor de `WHATSAPP_VERIFICACAO`;
   - campo assinado: `messages`.

## Entrega 1: vigia

- **Testes locais**: `python3 -m unittest discover -s scripts/tests -p 'test_*.py'` passa. É o mesmo job `scripts` da CI.
- **Conferência sem envio**: na VPS, `VIGIA_SEM_ENVIO=1 /opt/notas-vps/scripts/vigia.py` grava o `data/db/vigia.json`
  com a `fotografia` e nenhum aviso.
- **Cron**: depois da linha do cron, `tail /var/log/notas-vigia.log` mostra uma linha de conferência a cada 5 minutos.
- **SC-001 e SC-002**: parar um contêiner de teste com política de reinício, por exemplo com
  `docker run -d --restart unless-stopped --name vigia-teste busybox sleep 1` seguido de `docker stop vigia-teste`.
  - Entre 5 e 10 minutos depois, chega um aviso de começo, e só um.
  - `docker rm -f vigia-teste`: entre 5 e 10 minutos depois, chega o aviso de fim, com a duração.
- **SC-003**: um problema visto numa conferência só não gera aviso. Isso é coberto pelo teste `oscilacao`.
- **Sem a janela de 24 h**: o aviso sai pelo modelo. Com a janela, sai como texto livre. O teste `forma_de_envio` cobre
  os dois casos.

## Entrega 2: conversa só leitura

1. **Núcleo**: `dotnet test backend/Notas.Api.Tests --filter WhatsappNucleo`, também com
   `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
2. **Plug-in**: `dotnet test` no `hub-whatsapp`.
3. **Linha no `plugins.lock`**, num PR com o dono. O `/api/plugins` mostra o `whatsapp` como saudável.
4. **Verificação da Meta**: salvar o webhook na tela da Meta devolve sucesso.
5. **Do celular do dono**:
   - `status` responde em menos de 5 s;
   - "quanto gastei em novembro?" responde em menos de 30 s, com os valores (SC-004).
6. **De outro destino de teste**: `status` fica sem resposta, e a tela `/whatsapp/` mostra a mensagem como ignorada e
   mascarada (SC-005).
7. **POST forjado**: `curl -X POST https://cerebro.vsitefy.com.br/whatsapp/webhook -d '{}'` devolve 401 (FR-009).
8. **IA desligada nas Configurações**: `status` funciona, e uma pergunta livre recebe a explicação de que a IA está fora.
9. **Memória**: `docker stats --no-stream plugin-whatsapp` mostra até 100 MB depois de 10 perguntas (FR-021).

## Entrega 3: gravação com SIM

- `anota: teste do whatsapp` seguido de `SIM`: a nota aparece na Inbox do Cérebro.
- Mandar `SIM` de novo não cria outra nota (SC-006).
- `anota: outra` sem resposta por 10 minutos: nada é gravado.
- "apaga a nota X" recebe a recusa (FR-015).

## Varredura de segredos (SC-008)

Na VPS, o comando abaixo não acha nada:

```sh
grep -rEn 'EAA[A-Za-z0-9]{20,}|Bearer [A-Za-z0-9._-]{20,}' /var/log/notas-vigia.log /opt/notas-vps/data/db/vigia.json
```

No banco também não, com `select count(*) from whatsapp.whatsapp_mensagens where texto ~ 'EAA[A-Za-z0-9]{20,}'`.
