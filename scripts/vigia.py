#!/usr/bin/env python3
"""Vigia do servidor (spec 041): confere a VPS a cada 5 min e avisa o dono no WhatsApp quando algo quebra e quando volta.

Roda no cron do root, fora do hub, para avisar mesmo com o hub, o Postgres ou o Docker fora do ar:
  */5 * * * * [ -x /opt/notas-vps/scripts/vigia.py ] && /opt/notas-vps/scripts/vigia.py >> /var/log/notas-vigia.log 2>&1
Estado em data/db/vigia.json (o plug-in whatsapp lê). Configuração do WhatsApp em data/plugins/env/whatsapp.env.
Só a biblioteca padrão do Python 3. VIGIA_SEM_ENVIO=1 confere e grava sem mandar nada.
Contrato: specs/041-assistente-whatsapp/contracts/vigia.md. O teste diário do WhatsApp (spec 044):
specs/044-melhorias-chatbot-2/contracts/teste-diario.md; VIGIA_TESTE=0 desliga.
"""
from __future__ import annotations

import hashlib
import hmac
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.error
import urllib.request
from datetime import datetime, timedelta, timezone

BRASILIA = timezone(timedelta(hours=-3))  # sem horário de verão desde 2019
UM_DIA = timedelta(hours=24)
MARGEM_JANELA = timedelta(hours=23, minutes=50)
RETENCAO_FECHADOS = timedelta(days=30)
MAX_AVISOS_GUARDADOS = 100
MAX_HISTORICO = 6
VERSAO_ESTADO = 1

ERROS_CONHECIDOS = {
    "190": "token da Meta inválido ou vencido",
    "131030": "destino fora da lista de números de teste",
    "131047": "fora da janela de 24 h (precisa do modelo)",
    "130429": "limite de envio da Meta",
    "131026": "o número de destino não recebe mensagens",
    "config": "WhatsApp não configurado",
    "rede": "a API da Meta não respondeu",
}
# 132000 a 132015: modelo ausente, não aprovado, pausado ou com parâmetro errado.
ERROS_DE_MODELO = {str(c) for c in range(132000, 132016)}


# ---------------------------------------------------------------- tempo

def iso(d: datetime) -> str:
    return d.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def ler_iso(s: str | None) -> datetime | None:
    if not s:
        return None
    try:
        return datetime.fromisoformat(s.replace("Z", "+00:00")).astimezone(timezone.utc)
    except ValueError:
        return None


def hora_local(s: str | None) -> str:
    d = ler_iso(s)
    return d.astimezone(BRASILIA).strftime("%d/%m %H:%M") if d else "?"


def duracao(inicio: str | None, fim: str | None) -> str:
    a, b = ler_iso(inicio), ler_iso(fim)
    if not a or not b:
        return "?"
    minutos = max(0, int((b - a).total_seconds() // 60))
    if minutos < 60:
        return f"{minutos} min"
    h, m = divmod(minutos, 60)
    if h < 48:
        return f"{h} h {m:02d} min" if m else f"{h} h"
    return f"{h // 24} dias e {h % 24} h"


# ---------------------------------------------------------------- problemas (funções puras)

def problemas_de_conteineres(inspecao: list[dict], ignorar: set[str]) -> dict[str, str]:
    """Contêiner reiniciando, unhealthy ou parado com política de reinício (o deployer remove os desligados)."""
    vistos: dict[str, str] = {}
    for c in inspecao:
        nome = (c.get("Name") or "").lstrip("/")
        if not nome or nome in ignorar:
            continue
        estado = c.get("State") or {}
        status = estado.get("Status")
        saude = (estado.get("Health") or {}).get("Status")
        politica = ((c.get("HostConfig") or {}).get("RestartPolicy") or {}).get("Name") or "no"
        if status == "restarting":
            vistos[f"conteiner:{nome}"] = f"{nome} reiniciando sem parar"
        elif saude == "unhealthy":
            vistos[f"conteiner:{nome}"] = f"{nome} unhealthy"
        elif status in ("exited", "dead") and politica != "no":
            vistos[f"conteiner:{nome}"] = f"{nome} parado (código {estado.get('ExitCode', '?')})"
    return vistos


def problema_disco(usado_pct: float, maximo: float) -> dict[str, str]:
    return {"disco": f"disco em {usado_pct:.0f}%"} if usado_pct > maximo else {}


def memoria_de(meminfo: str) -> tuple[int, int, int]:
    """(MemAvailable MB, SwapTotal MB, SwapFree MB) a partir do /proc/meminfo."""
    v = {}
    for linha in meminfo.splitlines():
        m = re.match(r"(\w+):\s+(\d+)", linha)
        if m:
            v[m.group(1)] = int(m.group(2)) // 1024
    return v.get("MemAvailable", 0), v.get("SwapTotal", 0), v.get("SwapFree", 0)


def problema_memoria(meminfo: str, minimo_mb: int, swap_min_livre_pct: float) -> dict[str, str]:
    """Memória disponível abaixo do mínimo; swap cheio só conta com a memória também apertada (menos de 2× o mínimo).
    Na VPS o swap vive cheio de páginas paradas com ~480 MB disponíveis e sem troca (2026-11-28): sozinho, não é falha."""
    livre, swap_total, swap_livre = memoria_de(meminfo)
    partes = []
    if livre < minimo_mb:
        partes.append(f"só {livre} MB de memória livre")
    if swap_total > 0 and swap_livre * 100 / swap_total < swap_min_livre_pct and livre < 2 * minimo_mb:
        partes.append(f"swap {100 - swap_livre * 100 // swap_total}% cheio")
    return {"memoria": " e ".join(partes)} if partes else {}


def problema_backup(status: dict | None, agora: datetime, maximo_h: float) -> dict[str, str]:
    concluido = ler_iso((status or {}).get("concluidoEm"))
    if concluido is None:
        return {"backup": "backup local sem registro de conclusão"}
    idade = (agora - concluido).total_seconds() / 3600
    return {"backup": f"último backup local há {idade:.0f} h"} if idade > maximo_h else {}


def problema_backup_externo(estado: dict | None) -> dict[str, str]:
    vistos = {}
    for parte, nome in (("copia", "cópia externa do backup"), ("conferencia", "conferência da cópia externa")):
        p = (estado or {}).get(parte) or {}
        falha, ok = ler_iso(p.get("falhaEm")), ler_iso(p.get("concluidoEm"))
        if falha and (ok is None or falha > ok):
            erro = limpar_segredos(str(p.get("erro") or "erro"))[:120]
            vistos[f"backup-externo:{parte}"] = f"{nome} falhou em {hora_local(p.get('falhaEm'))}: {erro}"
    return vistos


SEGREDOS = re.compile(r"(EAA[A-Za-z0-9]{20,}|Bearer\s+\S+|sk-[A-Za-z0-9_-]{10,}|gh[pousr]_[A-Za-z0-9]{20,}"
                      r"|github_pat_[A-Za-z0-9_]{20,}|Password=[^;\s]+)", re.IGNORECASE)


def limpar_segredos(texto: str) -> str:
    return SEGREDOS.sub("[oculto]", texto)


# ---------------------------------------------------------------- estado

def estado_vazio() -> dict:
    return {"versao": VERSAO_ESTADO, "incidentes": {}, "avisos": [], "conta": {"ultimoEnvioOk": None, "ultimoErro": None},
            "envios24h": [], "resumoAcumulado": [], "fotografia": None}


def _novo_aviso(estado: dict, tipo: str, chaves: list[str], texto: str, agora: datetime) -> dict:
    base = agora.astimezone(timezone.utc).strftime("%Y%m%d%H%M")
    n = sum(1 for a in estado["avisos"] if a["id"].startswith(base)) + 1
    aviso = {"id": f"{base}-{n}", "tipo": tipo, "chaves": chaves, "texto": texto, "forma": None, "situacao": "pendente",
             "tentativas": 0, "criadoEm": iso(agora), "enviadoEm": None, "metaId": None}
    estado["avisos"].append(aviso)
    return aviso


def avancar_estado(estado: dict, vistos: dict[str, str], agora: datetime) -> list[dict]:
    """Aplica uma conferência ao estado (FR-002 a FR-004) e devolve os avisos novos (já em estado["avisos"])."""
    inc = estado["incidentes"]
    agora_s = iso(agora)
    comecos, fins, lembretes = [], [], []

    for chave, detalhe in vistos.items():
        i = inc.get(chave)
        if i is None or i["estado"] == "fechado":
            i = inc[chave] = {"chave": chave, "estado": "suspeito", "detalhe": detalhe, "vistoEm": agora_s,
                              "abertoEm": None, "recuperandoEm": None, "fechadoEm": None, "conferencias": 0,
                              "ultimoAviso": None, "historico": []}
        elif i["estado"] == "suspeito":
            i.update(estado="aberto", abertoEm=agora_s, ultimoAviso=agora_s)
            comecos.append(chave)
        elif i["estado"] == "recuperando":
            i.update(estado="aberto", recuperandoEm=None)
        elif i["estado"] == "aberto":
            ultimo = ler_iso(i.get("ultimoAviso"))
            if ultimo is None or agora - ultimo >= UM_DIA:
                i["ultimoAviso"] = agora_s
                lembretes.append(chave)
        i["detalhe"] = detalhe
        i["conferencias"] += 1
        i["historico"] = (i["historico"] + [{"em": agora_s, "detalhe": detalhe}])[-MAX_HISTORICO:]

    for chave in list(inc):
        if chave in vistos:
            continue
        i = inc[chave]
        if i["estado"] == "suspeito":
            del inc[chave]  # oscilação: sumiu antes da segunda conferência (SC-003)
        elif i["estado"] == "aberto":
            i.update(estado="recuperando", recuperandoEm=agora_s, conferencias=0)
        elif i["estado"] == "recuperando":
            i.update(estado="fechado", fechadoEm=agora_s)
            fins.append(chave)
        elif i["estado"] == "fechado" and agora - (ler_iso(i.get("fechadoEm")) or agora) > RETENCAO_FECHADOS:
            del inc[chave]

    novos = []
    if comecos:
        novos.append(_novo_aviso(estado, "comeco", comecos, texto_de_comeco([inc[c] for c in comecos]), agora))
    if fins:
        novos.append(_novo_aviso(estado, "fim", fins, texto_de_fim([inc[c] for c in fins]), agora))
    if lembretes:
        novos.append(_novo_aviso(estado, "lembrete", lembretes, texto_de_lembrete([inc[c] for c in lembretes]), agora))
    return novos


# ---------------------------------------------------------------- textos

def texto_de_comeco(incs: list[dict]) -> str:
    desde = min(i["vistoEm"] for i in incs)
    titulo = "1 problema" if len(incs) == 1 else f"{len(incs)} problemas"
    itens = "\n".join(f"• {i['detalhe']}" for i in incs)
    return f"⚠️ Servidor do hub: {titulo} desde {hora_local(desde)}.\n{itens}\nResponda *detalhes* para ver mais."


def texto_de_fim(incs: list[dict]) -> str:
    linhas = [f"• {i['detalhe']}: resolvido às {hora_local(i['recuperandoEm'])} ({duracao(i['vistoEm'], i['recuperandoEm'])})"
              for i in incs]
    return "✅ Servidor do hub, resolvido:\n" + "\n".join(linhas)


def texto_de_lembrete(incs: list[dict]) -> str:
    linhas = [f"• {i['detalhe']} desde {hora_local(i['vistoEm'])} ({duracao(i['vistoEm'], i['historico'][-1]['em'])})"
              for i in incs]
    return "⏰ Ainda aberto:\n" + "\n".join(linhas)


def parametro_do_modelo(aviso: dict) -> str:
    """Hora local em que o aviso nasceu: "Alerta do seu servidor: um problema foi detectado em {{1}}. Responda detalhes
    para ver o que aconteceu." A Meta classifica como Marketing um modelo cuja variável é texto livre."""
    return hora_local(aviso.get("criadoEm"))


def em_uma_linha(texto: str) -> str:
    """Uma linha só, para o resumo acumulado, até 900 caracteres."""
    t = texto.replace("Responda *detalhes* para ver mais.", "")
    t = re.sub(r"\s*\n\s*•\s*", "; ", t)
    t = re.sub(r"\s+", " ", t).strip(" ;")
    return t[:900]


# ---------------------------------------------------------------- envio: teto e forma

def sem_nono_digito(numero: str) -> str:
    d = re.sub(r"\D", "", numero or "")
    return d[:4] + d[5:] if len(d) == 13 and d.startswith("55") and d[4] == "9" else d


def destino_do_aviso(cfg: dict, janela: dict | None) -> str:
    """O número do dono como a Meta mandou na última mensagem dele (waId da janela). O celular do Brasil pode vir sem o
    nono dígito, e o WHATSAPP_DESTINO com o 9 não recebe nada. Só vale se for o mesmo número do destino."""
    wa = re.sub(r"\D", "", str((janela or {}).get("waId") or ""))
    return wa if wa and sem_nono_digito(wa) == sem_nono_digito(cfg["destino"]) else cfg["destino"]


def forma_de_envio(janela: dict | None, agora: datetime) -> str:
    ultima = ler_iso((janela or {}).get("ultimaDoDono"))
    return "texto" if ultima and agora < ultima + MARGEM_JANELA else "modelo"


def aplicar_teto(estado: dict, agora: datetime, teto: int) -> list[dict]:
    """Avisos que podem sair agora (FR-008). Os que passam do teto vão para o resumo acumulado; pendente com mais de
    24 h também, para não se perder nem sair fora de hora. O resumo sai primeiro quando há vaga."""
    estado["envios24h"] = [e for e in estado["envios24h"] if (ler_iso(e) or agora) > agora - UM_DIA]
    vagas = teto - len(estado["envios24h"])
    pendentes = [a for a in estado["avisos"] if a["situacao"] == "pendente"]
    saem = []
    for a in pendentes:
        if agora - (ler_iso(a["criadoEm"]) or agora) > UM_DIA:
            a["situacao"] = "falhou"
            estado["resumoAcumulado"].append(em_uma_linha(a["texto"]))
    if estado["resumoAcumulado"] and vagas > 0:
        itens = estado["resumoAcumulado"]
        estado["resumoAcumulado"] = []
        corpo = "\n".join(f"• {x}" for x in itens[-15:])
        extra = f"\n(+{len(itens) - 15} mais antigos)" if len(itens) > 15 else ""
        saem.append(_novo_aviso(estado, "resumo", [], f"📋 Resumo dos avisos que passaram do limite de {teto} em 24 h:\n"
                                f"{corpo}{extra}", agora))
        vagas -= 1
    for a in [a for a in estado["avisos"] if a["situacao"] == "pendente" and a not in saem]:
        if vagas > 0:
            saem.append(a)
            vagas -= 1
        else:
            a["situacao"] = "resumido"
            estado["resumoAcumulado"].append(em_uma_linha(a["texto"]))
    return saem


def corpo_da_mensagem(aviso: dict, forma: str, cfg: dict) -> dict:
    if forma == "texto":
        return {"messaging_product": "whatsapp", "to": cfg["destino"], "type": "text",
                "text": {"preview_url": False, "body": aviso["texto"][:4096]}}
    return {"messaging_product": "whatsapp", "to": cfg["destino"], "type": "template",
            "template": {"name": cfg["modelo"], "language": {"code": "pt_BR"},
                         "components": [{"type": "body",
                                         "parameters": [{"type": "text", "text": parametro_do_modelo(aviso)}]}]}}


def erro_da_resposta(corpo: bytes) -> str:
    try:
        return str(json.loads(corpo.decode("utf-8", "replace")).get("error", {}).get("code", "http"))
    except (ValueError, AttributeError):
        return "http"


def enviar_meta(corpo: dict, cfg: dict, abrir=urllib.request.urlopen) -> tuple[bool, str | None, str | None]:
    """(ok, wamid, código do erro). O token vai só no cabeçalho; o corpo da resposta nunca é registrado."""
    url = f"https://graph.facebook.com/{cfg['versao']}/{cfg['numero_id']}/messages"
    req = urllib.request.Request(url, data=json.dumps(corpo).encode(), method="POST",
                                 headers={"Authorization": f"Bearer {cfg['token']}", "Content-Type": "application/json"})
    try:
        with abrir(req, timeout=10) as r:
            dados = json.loads(r.read().decode())
            return True, ((dados.get("messages") or [{}])[0]).get("id"), None
    except urllib.error.HTTPError as e:
        return False, None, erro_da_resposta(e.read())
    except (urllib.error.URLError, TimeoutError, OSError, ValueError):
        return False, None, "rede"


def resumo_do_erro(codigo: str) -> str:
    if codigo in ERROS_DE_MODELO:
        return "modelo de mensagem ausente, não aprovado ou com parâmetro errado"
    return ERROS_CONHECIDOS.get(codigo, f"erro {codigo} da API da Meta")


def enviar_avisos(estado: dict, saem: list[dict], cfg: dict | None, janela: dict | None, agora: datetime,
                  enviar=enviar_meta) -> list[str]:
    log = []
    if not saem:
        return log
    if cfg is None:
        estado["conta"]["ultimoErro"] = {"em": iso(agora), "codigo": "config", "resumo": resumo_do_erro("config")}
        return [f"{len(saem)} aviso(s) pendente(s): WhatsApp não configurado"]
    cfg = {**cfg, "destino": destino_do_aviso(cfg, janela)}
    for a in saem:
        forma = forma_de_envio(janela, agora)
        ok, wamid, codigo = enviar(corpo_da_mensagem(a, forma, cfg), cfg)
        if not ok and forma == "texto" and codigo == "131047":  # a janela fechou antes do previsto
            forma = "modelo"
            ok, wamid, codigo = enviar(corpo_da_mensagem(a, forma, cfg), cfg)
        a["forma"] = forma
        if ok:
            a.update(situacao="enviado", enviadoEm=iso(agora), metaId=wamid)
            estado["envios24h"].append(iso(agora))
            estado["conta"]["ultimoEnvioOk"] = iso(agora)
            log.append(f"aviso {a['id']} ({a['tipo']}) enviado como {forma}")
        else:
            a["tentativas"] += 1
            estado["conta"]["ultimoErro"] = {"em": iso(agora), "codigo": codigo, "resumo": resumo_do_erro(codigo or "")}
            log.append(f"aviso {a['id']} ({a['tipo']}) falhou: {resumo_do_erro(codigo or '')}")
    estado["avisos"] = estado["avisos"][-MAX_AVISOS_GUARDADOS:]
    return log


# ---------------------------------------------------------------- teste diário do WhatsApp (spec 044)

HORA_DO_TESTE = 4            # a primeira rodada depois das 4h de Brasília
ESPERA_DO_TESTE = timedelta(seconds=90)
CHAVE_DO_TESTE = "whatsapp:teste"


def precisa_do_teste(teste: dict | None, agora: datetime) -> str | None:
    """O dia (aaaa-mm-dd, Brasília) se o teste de hoje ainda não saiu; senão None."""
    local = agora.astimezone(BRASILIA)
    dia = local.date().isoformat()
    if local.hour < HORA_DO_TESTE or (teste or {}).get("dia") == dia:
        return None
    return dia


def corpo_do_teste(cfg: dict, dia: str) -> bytes:
    """O mesmo formato que a Meta manda, com uma mensagem de texto 'ping-teste' do número do dono."""
    mensagem = {"id": f"teste-e2e-{dia}", "from": cfg["destino"], "timestamp": "0", "type": "text",
                "text": {"body": "ping-teste"}}
    corpo = {"object": "whatsapp_business_account", "entry": [{"changes": [{"field": "messages", "value": {
        "metadata": {"phone_number_id": cfg["numero_id"]}, "messages": [mensagem]}}]}]}
    return json.dumps(corpo, separators=(",", ":")).encode()


def assinatura(corpo: bytes, segredo: str) -> str:
    return "sha256=" + hmac.new(segredo.encode(), corpo, hashlib.sha256).hexdigest()


def teste_enviado(teste: dict | None, dia: str, http: int | None, agora: datetime) -> dict:
    """Registra o pedido. O motivo de ontem fica até a conferência, para o incidente não fechar e reabrir à toa."""
    novo = {"dia": dia, "id": f"teste-e2e-{dia}", "enviadoEm": iso(agora), "http": http,
            "conferido": False, "motivo": (teste or {}).get("motivo")}
    if http != 200:
        novo.update(conferido=True, motivo="o webhook não respondeu" if http is None else f"o webhook respondeu {http}")
    return novo


def conferir_teste(teste: dict | None, arquivo: dict | None, agora: datetime) -> dict | None:
    """Depois de 90 s, lê o arquivo que o plug-in grava: { id, ok, etapa, em }."""
    if not teste or teste.get("conferido"):
        return teste
    enviado = ler_iso(teste.get("enviadoEm"))
    if enviado and agora - enviado < ESPERA_DO_TESTE:
        return teste
    if not arquivo or arquivo.get("id") != teste["id"]:
        motivo = "o plug-in não respondeu"
    elif arquivo.get("ok") is not True:
        motivo = f"o plug-in parou em {arquivo.get('etapa') or '?'}"
    else:
        motivo = None
    return {**teste, "conferido": True, "motivo": motivo}


def problema_do_teste(teste: dict | None) -> dict[str, str]:
    motivo = (teste or {}).get("motivo")
    return {CHAVE_DO_TESTE: f"o teste diário do WhatsApp falhou: {motivo}"} if motivo else {}


def config_do_teste(env: dict[str, str]) -> dict | None:
    """Sem o App Secret no ambiente da vigia, o teste não roda (e não abre incidente)."""
    segredo = env.get("WHATSAPP_SEGREDO_APP", "")
    numero_id = env.get("WHATSAPP_NUMERO_ID", "")
    destino = re.sub(r"\D", "", env.get("WHATSAPP_DESTINO", ""))
    if env.get("VIGIA_TESTE") == "0" or not (segredo and numero_id and destino):
        return None
    return {"segredo": segredo, "numero_id": numero_id, "destino": destino,
            "url": env.get("VIGIA_WEBHOOK_URL") or "https://cerebro.vsitefy.com.br/whatsapp/webhook"}


def postar_teste(url: str, corpo: bytes, assinado: str, abrir=urllib.request.urlopen) -> int | None:
    req = urllib.request.Request(url, data=corpo, method="POST", headers={
        "Content-Type": "application/json", "X-Hub-Signature-256": assinado, "User-Agent": "notas-vigia"})
    try:
        with abrir(req, timeout=15) as r:
            return r.status
    except urllib.error.HTTPError as e:
        return e.code
    except (urllib.error.URLError, TimeoutError, OSError, ValueError):
        return None


def rodar_teste(estado: dict, env: dict[str, str], arquivo: dict | None, agora: datetime,
                abrir=urllib.request.urlopen) -> dict[str, str]:
    """Uma rodada: confere o pedido anterior, manda o de hoje se for a hora e devolve o problema, se houver."""
    cfg = config_do_teste(env)
    if cfg is None:
        estado.pop("testeDiario", None)
        return {}
    teste = conferir_teste(estado.get("testeDiario"), arquivo, agora)
    dia = precisa_do_teste(teste, agora)
    if dia:
        corpo = corpo_do_teste(cfg, dia)
        teste = teste_enviado(teste, dia, postar_teste(cfg["url"], corpo, assinatura(corpo, cfg["segredo"]), abrir), agora)
    if teste is not None:
        estado["testeDiario"] = teste
    return problema_do_teste(teste)


# ---------------------------------------------------------------- configuração e coleta (efeitos)

def ler_env(caminho: str) -> dict[str, str]:
    """Linhas NOME=valor, sem executar nada (nunca 'source')."""
    v = {}
    try:
        with open(caminho, encoding="utf-8") as f:
            for linha in f:
                m = re.match(r"\s*([A-Z0-9_]+)=(.*)$", linha.rstrip("\r\n"))
                if m:
                    v[m.group(1)] = m.group(2).strip().strip('"').strip("'")
    except OSError:
        pass
    return v


def config_whatsapp(env: dict[str, str]) -> dict | None:
    cfg = {"token": env.get("WHATSAPP_TOKEN", ""), "numero_id": env.get("WHATSAPP_NUMERO_ID", ""),
           "destino": re.sub(r"\D", "", env.get("WHATSAPP_DESTINO", "")),
           "modelo": env.get("WHATSAPP_MODELO") or "aviso_servidor",
           "versao": env.get("WHATSAPP_GRAPH_VERSAO") or "v23.0"}
    return cfg if cfg["token"] and cfg["numero_id"] and cfg["destino"] else None


def ler_json(caminho: str) -> dict | None:
    try:
        with open(caminho, encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return None


def gravar_json(caminho: str, dados: dict) -> None:
    pasta = os.path.dirname(caminho) or "."
    fd, tmp = tempfile.mkstemp(dir=pasta, prefix=".vigia-")
    with os.fdopen(fd, "w", encoding="utf-8") as f:
        json.dump(dados, f, ensure_ascii=False, indent=1)
    os.chmod(tmp, 0o644)
    os.replace(tmp, caminho)


def hub_responde(url: str) -> bool:
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "notas-vigia"}), timeout=10) as r:
            return 200 <= r.status < 300
    except (urllib.error.URLError, TimeoutError, OSError, ValueError):
        return False


def inspecao_docker() -> list[dict] | None:
    try:
        ids = subprocess.run(["docker", "ps", "-aq"], capture_output=True, text=True, timeout=15, check=True).stdout.split()
        if not ids:
            return []
        saida = subprocess.run(["docker", "inspect", *ids], capture_output=True, text=True, timeout=15).stdout
        return json.loads(saida or "[]")
    except (OSError, subprocess.SubprocessError, ValueError):
        return None


def coletar(base: str, env: dict, agora: datetime) -> tuple[dict[str, str], dict]:
    vistos: dict[str, str] = {}
    url = env.get("VIGIA_HUB_URL") or "https://cerebro.vsitefy.com.br/api/health"
    hub_ok = hub_responde(url)
    if not hub_ok:
        vistos["hub"] = "hub fora do ar"
    inspecao = inspecao_docker()
    if inspecao is None:
        vistos["docker"] = "o Docker não responde"
    else:
        vistos.update(problemas_de_conteineres(inspecao, set((env.get("VIGIA_IGNORAR") or "").split())))
    uso = shutil.disk_usage("/")
    disco = uso.used * 100 / uso.total
    vistos.update(problema_disco(disco, float(env.get("VIGIA_DISCO_MAX") or 85)))
    try:
        with open("/proc/meminfo", encoding="utf-8") as f:
            meminfo = f.read()
    except OSError:
        meminfo = ""
    if meminfo:
        vistos.update(problema_memoria(meminfo, int(env.get("VIGIA_MEMORIA_MIN_MB") or 150),
                                       float(env.get("VIGIA_SWAP_MIN_LIVRE") or 10)))
    status = ler_json(os.path.join(base, "data/db/backup-status.json"))
    vistos.update(problema_backup(status, agora, float(env.get("VIGIA_BACKUP_MAX_H") or 36)))
    vistos.update(problema_backup_externo(ler_json(os.path.join(base, "data/db/backup-externo.json"))))
    livre, swap_total, swap_livre = memoria_de(meminfo)
    concluido = ler_iso((status or {}).get("concluidoEm"))
    foto = {"em": iso(agora), "hubOk": hub_ok, "discoPct": round(disco), "memoriaLivreMb": livre,
            "swapLivrePct": round(swap_livre * 100 / swap_total) if swap_total else None,
            "conteineres": len(inspecao) if inspecao is not None else None,
            "backupIdadeH": round((agora - concluido).total_seconds() / 3600) if concluido else None,
            "problemas": [{"chave": k, "detalhe": v} for k, v in sorted(vistos.items())]}
    return vistos, foto


def principal() -> int:
    import fcntl  # só existe no Linux; os testes não chegam aqui

    base = os.environ.get("BASE_DIR", "/opt/notas-vps")
    caminho = os.environ.get("VIGIA_ESTADO", os.path.join(base, "data/db/vigia.json"))
    trava = open(os.environ.get("VIGIA_TRAVA", "/run/notas-vigia.lock"), "w")
    try:
        fcntl.flock(trava, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        return 0
    agora = datetime.now(timezone.utc)
    env = {**ler_env(os.environ.get("VIGIA_ENV", os.path.join(base, "data/plugins/env/whatsapp.env"))),
           **{k: v for k, v in os.environ.items() if k.startswith("VIGIA_")}}
    estado = ler_json(caminho) or estado_vazio()
    vistos, estado["fotografia"] = coletar(base, env, agora)
    arquivo_teste = ler_json(os.environ.get("VIGIA_ARQUIVO_TESTE", os.path.join(base, "data/db/whatsapp-teste.json")))
    # Com o hub fora do ar o teste não diz nada novo: fica o resultado anterior e o pedido sai na próxima rodada.
    vistos.update(problema_do_teste(estado.get("testeDiario")) if "hub" in vistos
                  else rodar_teste(estado, env, arquivo_teste, agora))
    novos = avancar_estado(estado, vistos, agora)
    log = [f"{len(novos)} aviso(s) novo(s)"] if novos else []
    if env.get("VIGIA_SEM_ENVIO") != "1":
        janela = ler_json(os.environ.get("VIGIA_JANELA", os.path.join(base, "data/db/whatsapp-janela.json")))
        saem = aplicar_teto(estado, agora, int(env.get("VIGIA_TETO_24H") or 20))
        log += enviar_avisos(estado, saem, config_whatsapp(env), janela, agora)
    gravar_json(caminho, estado)
    abertos = sum(1 for i in estado["incidentes"].values() if i["estado"] in ("aberto", "recuperando"))
    linha = f"{agora.astimezone(BRASILIA):%Y-%m-%d %H:%M} vigia: {len(vistos)} problema(s) visto(s), {abertos} aberto(s)"
    print(limpar_segredos("; ".join([linha, *log])))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(principal())
    except Exception as e:  # o cron não manda e-mail; o erro fica no log, sem segredo
        print(limpar_segredos(f"{datetime.now(BRASILIA):%Y-%m-%d %H:%M} vigia: erro {type(e).__name__}: {e}"))
        sys.exit(0)
