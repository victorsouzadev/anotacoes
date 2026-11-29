"""Testes da vigia (scripts/vigia.py, spec 041). Sem Docker nem rede:
  python3 -m unittest discover -s scripts/tests -p 'test_*.py'
"""
import importlib.util
import json
import os
import tempfile
import unittest
from datetime import datetime, timedelta, timezone

_spec = importlib.util.spec_from_file_location("vigia", os.path.join(os.path.dirname(__file__), "..", "vigia.py"))
vigia = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(vigia)

T0 = datetime(2026, 11, 28, 17, 0, tzinfo=timezone.utc)  # 14:00 em Brasília
CINCO = timedelta(minutes=5)
CFG = {"token": "EAATOKENFALSO1234567890abcdef", "numero_id": "123", "destino": "5594991035571",
       "modelo": "aviso_servidor", "versao": "v23.0"}


def conferencias(estado, sequencia, inicio=T0):
    """Aplica uma lista de conferências ({chave: detalhe}) de 5 em 5 min; devolve os avisos novos de cada uma."""
    return [vigia.avancar_estado(estado, vistos, inicio + n * CINCO) for n, vistos in enumerate(sequencia)]


class EnvioFalso:
    def __init__(self, respostas=None):
        self.respostas = list(respostas or [])
        self.corpos = []

    def __call__(self, corpo, cfg):
        self.corpos.append(corpo)
        return self.respostas.pop(0) if self.respostas else (True, f"wamid.{len(self.corpos)}", None)


class Problemas(unittest.TestCase):
    def test_conteineres(self):
        inspecao = [
            {"Name": "/ok", "State": {"Status": "running", "Health": {"Status": "healthy"}}},
            {"Name": "/doente", "State": {"Status": "running", "Health": {"Status": "unhealthy"}}},
            {"Name": "/loop", "State": {"Status": "restarting"}},
            {"Name": "/parado", "State": {"Status": "exited", "ExitCode": 1},
             "HostConfig": {"RestartPolicy": {"Name": "unless-stopped"}}},
            {"Name": "/tarefa-unica", "State": {"Status": "exited", "ExitCode": 0},
             "HostConfig": {"RestartPolicy": {"Name": "no"}}},
            {"Name": "/ignorado", "State": {"Status": "restarting"}},
        ]
        vistos = vigia.problemas_de_conteineres(inspecao, {"ignorado"})
        self.assertEqual(sorted(vistos), ["conteiner:doente", "conteiner:loop", "conteiner:parado"])
        self.assertIn("unhealthy", vistos["conteiner:doente"])

    def test_disco_e_memoria(self):
        self.assertEqual(vigia.problema_disco(85, 85), {})
        self.assertIn("91%", vigia.problema_disco(91.2, 85)["disco"])
        meminfo = "MemTotal: 1990000 kB\nMemAvailable: 102400 kB\nSwapTotal: 2097152 kB\nSwapFree: 104857 kB\n"
        detalhe = vigia.problema_memoria(meminfo, 150, 10)["memoria"]
        self.assertIn("100 MB", detalhe)
        self.assertIn("swap", detalhe)
        self.assertEqual(vigia.problema_memoria("MemAvailable: 512000 kB\nSwapTotal: 0 kB\nSwapFree: 0 kB\n", 150, 10), {})
        # Swap cheio de páginas paradas, com memória sobrando (a VPS em 2026-11-28): não é problema.
        self.assertEqual(vigia.problema_memoria("MemAvailable: 497988 kB\nSwapTotal: 1048572 kB\nSwapFree: 0 kB\n", 150, 10), {})
        # Swap cheio e memória apertada (menos de 2× o mínimo): é.
        self.assertIn("swap 100% cheio",
                      vigia.problema_memoria("MemAvailable: 250000 kB\nSwapTotal: 1048572 kB\nSwapFree: 0 kB\n", 150, 10)["memoria"])

    def test_backup(self):
        self.assertIn("backup", vigia.problema_backup(None, T0, 36))
        self.assertEqual(vigia.problema_backup({"concluidoEm": vigia.iso(T0 - timedelta(hours=20))}, T0, 36), {})
        self.assertIn("40 h", vigia.problema_backup({"concluidoEm": vigia.iso(T0 - timedelta(hours=40))}, T0, 36)["backup"])

    def test_backup_externo(self):
        ok = {"copia": {"concluidoEm": "2026-11-27T04:10:00Z", "falhaEm": "2026-11-26T04:10:00Z"}}
        self.assertEqual(vigia.problema_backup_externo(ok), {})
        falha = {"copia": {"concluidoEm": "2026-11-25T04:10:00Z", "falhaEm": "2026-11-26T04:10:00Z",
                           "erro": "Bearer abc.def.ghi recusado"}}
        detalhe = vigia.problema_backup_externo(falha)["backup-externo:copia"]
        self.assertIn("26/11 01:10", detalhe)
        self.assertNotIn("abc.def", detalhe)


class Estados(unittest.TestCase):
    def test_oscilacao_nao_avisa(self):
        e = vigia.estado_vazio()
        avisos = conferencias(e, [{"hub": "hub fora do ar"}, {}, {}])
        self.assertEqual([len(a) for a in avisos], [0, 0, 0])
        self.assertEqual(e["incidentes"], {})

    def test_comeco_e_fim_sem_repetir(self):
        e = vigia.estado_vazio()
        fora = {"hub": "hub fora do ar"}
        avisos = conferencias(e, [fora, fora, fora, fora, {}, {}, {}])
        self.assertEqual([[x["tipo"] for x in a] for a in avisos], [[], ["comeco"], [], [], [], ["fim"], []])
        self.assertIn("desde 28/11 14:00", avisos[1][0]["texto"])
        self.assertIn("resolvido às 28/11 14:20 (20 min)", avisos[5][0]["texto"])
        self.assertEqual(e["incidentes"]["hub"]["estado"], "fechado")

    def test_volta_rapida_nao_fecha(self):
        e = vigia.estado_vazio()
        fora = {"hub": "hub fora do ar"}
        avisos = conferencias(e, [fora, fora, {}, fora, fora])
        self.assertEqual(sum(len(a) for a in avisos), 1)
        self.assertEqual(e["incidentes"]["hub"]["estado"], "aberto")

    def test_lembrete_a_cada_24h(self):
        e = vigia.estado_vazio()
        doente = {"conteiner:web": "web unhealthy"}
        conferencias(e, [doente, doente])
        self.assertEqual(vigia.avancar_estado(e, doente, T0 + timedelta(hours=23)), [])
        lembrete = vigia.avancar_estado(e, doente, T0 + timedelta(hours=24, minutes=5))
        self.assertEqual([a["tipo"] for a in lembrete], ["lembrete"])
        self.assertEqual(vigia.avancar_estado(e, doente, T0 + timedelta(hours=25)), [])

    def test_varios_numa_mensagem(self):
        e = vigia.estado_vazio()
        dois = {"hub": "hub fora do ar", "disco": "disco em 91%"}
        avisos = conferencias(e, [dois, dois])
        self.assertEqual(len(avisos[1]), 1)
        self.assertEqual(sorted(avisos[1][0]["chaves"]), ["disco", "hub"])
        self.assertIn("2 problemas", avisos[1][0]["texto"])

    def test_fechado_some_depois_de_30_dias(self):
        e = vigia.estado_vazio()
        fora = {"hub": "x"}
        conferencias(e, [fora, fora, {}, {}])
        vigia.avancar_estado(e, {}, T0 + timedelta(days=31))
        self.assertEqual(e["incidentes"], {})


class Envio(unittest.TestCase):
    def test_forma_de_envio(self):
        self.assertEqual(vigia.forma_de_envio(None, T0), "modelo")
        self.assertEqual(vigia.forma_de_envio({"ultimaDoDono": vigia.iso(T0 - timedelta(hours=2))}, T0), "texto")
        self.assertEqual(vigia.forma_de_envio({"ultimaDoDono": vigia.iso(T0 - timedelta(hours=23, minutes=55))}, T0), "modelo")

    def test_resumo_em_uma_linha(self):
        p = vigia.em_uma_linha("⚠️ Servidor do hub: 2 problemas desde 28/11 14:00.\n• hub fora\n• disco 91%\n"
                               "Responda *detalhes* para ver mais.")
        self.assertNotIn("\n", p)
        self.assertEqual(p, "⚠️ Servidor do hub: 2 problemas desde 28/11 14:00.; hub fora; disco 91%")
        self.assertLessEqual(len(vigia.em_uma_linha("a" * 2000)), 900)

    def test_parametro_do_modelo_e_a_hora_do_aviso(self):
        # A variável do modelo é só a hora: com texto livre, a Meta classifica o modelo como Marketing.
        self.assertEqual(vigia.parametro_do_modelo({"criadoEm": vigia.iso(T0)}), "28/11 14:00")

    def test_destino_usa_o_wa_id_da_janela(self):
        # A Meta manda o celular do Brasil sem o nono dígito; o destino com o 9 não recebe.
        self.assertEqual(vigia.destino_do_aviso(CFG, {"waId": "559491035571"}), "559491035571")
        self.assertEqual(vigia.destino_do_aviso(CFG, None), "5594991035571")
        self.assertEqual(vigia.destino_do_aviso(CFG, {"ultimaDoDono": vigia.iso(T0)}), "5594991035571")
        self.assertEqual(vigia.destino_do_aviso(CFG, {"waId": "5511987654321"}), "5594991035571")  # outro número

    def test_modelo_sai_para_o_wa_id_da_janela(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        envio = EnvioFalso()
        janela = {"ultimaDoDono": vigia.iso(T0 - timedelta(days=2)), "waId": "559491035571"}
        vigia.enviar_avisos(e, vigia.aplicar_teto(e, T0 + CINCO, 20), CFG, janela, T0 + CINCO, envio)
        self.assertEqual(envio.corpos[0]["type"], "template")
        self.assertEqual(envio.corpos[0]["to"], "559491035571")

    def _abrir(self, e):
        fora = {"hub": "hub fora do ar"}
        conferencias(e, [fora, fora])

    def test_envia_texto_na_janela_e_modelo_fora(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        envio = EnvioFalso()
        agora = T0 + CINCO
        saem = vigia.aplicar_teto(e, agora, 20)
        vigia.enviar_avisos(e, saem, CFG, {"ultimaDoDono": vigia.iso(agora - timedelta(hours=1))}, agora, envio)
        self.assertEqual(envio.corpos[0]["type"], "text")
        self.assertEqual(e["avisos"][0]["situacao"], "enviado")
        self.assertEqual(e["avisos"][0]["metaId"], "wamid.1")
        vigia.avancar_estado(e, {}, agora + CINCO)
        vigia.avancar_estado(e, {}, agora + 2 * CINCO)
        saem = vigia.aplicar_teto(e, agora + 2 * CINCO, 20)
        vigia.enviar_avisos(e, saem, CFG, None, agora + 2 * CINCO, envio)
        self.assertEqual(envio.corpos[1]["type"], "template")
        self.assertEqual(envio.corpos[1]["template"]["name"], "aviso_servidor")
        self.assertEqual(envio.corpos[1]["template"]["components"][0]["parameters"], [{"type": "text", "text": "28/11 14:15"}])

    def test_janela_fechada_cai_para_o_modelo(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        envio = EnvioFalso([(False, None, "131047")])
        saem = vigia.aplicar_teto(e, T0 + CINCO, 20)
        vigia.enviar_avisos(e, saem, CFG, {"ultimaDoDono": vigia.iso(T0)}, T0 + CINCO, envio)
        self.assertEqual([c["type"] for c in envio.corpos], ["text", "template"])
        self.assertEqual(e["avisos"][0]["forma"], "modelo")

    def test_falha_fica_pendente_e_sai_depois_sem_duplicar(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        envio = EnvioFalso([(False, None, "132001")])
        vigia.enviar_avisos(e, vigia.aplicar_teto(e, T0 + CINCO, 20), CFG, None, T0 + CINCO, envio)
        self.assertEqual(e["avisos"][0]["situacao"], "pendente")
        self.assertIn("modelo", e["conta"]["ultimoErro"]["resumo"])
        vigia.avancar_estado(e, {"hub": "hub fora do ar"}, T0 + 2 * CINCO)
        vigia.enviar_avisos(e, vigia.aplicar_teto(e, T0 + 2 * CINCO, 20), CFG, None, T0 + 2 * CINCO, envio)
        self.assertEqual(len(e["avisos"]), 1)
        self.assertEqual(e["avisos"][0]["situacao"], "enviado")
        self.assertEqual(e["avisos"][0]["tentativas"], 1)

    def test_sem_configuracao(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        log = vigia.enviar_avisos(e, vigia.aplicar_teto(e, T0 + CINCO, 20), None, None, T0 + CINCO, EnvioFalso())
        self.assertEqual(e["avisos"][0]["situacao"], "pendente")
        self.assertEqual(e["conta"]["ultimoErro"]["codigo"], "config")
        self.assertIn("não configurado", log[0])

    def test_teto_de_20_vira_resumo(self):
        e = vigia.estado_vazio()
        e["envios24h"] = [vigia.iso(T0 - timedelta(hours=1))] * 20
        self._abrir(e)
        saem = vigia.aplicar_teto(e, T0 + CINCO, 20)
        self.assertEqual(saem, [])
        self.assertEqual(e["avisos"][0]["situacao"], "resumido")
        self.assertEqual(len(e["resumoAcumulado"]), 1)
        # 23 h depois as 20 vagas voltam: sai um resumo só
        saem = vigia.aplicar_teto(e, T0 + timedelta(hours=23, minutes=5), 20)
        self.assertEqual([a["tipo"] for a in saem], ["resumo"])
        self.assertEqual(e["resumoAcumulado"], [])

    def test_pendente_velho_vai_para_o_resumo(self):
        e = vigia.estado_vazio()
        self._abrir(e)
        saem = vigia.aplicar_teto(e, T0 + timedelta(hours=25), 20)
        self.assertEqual(e["avisos"][0]["situacao"], "falhou")
        self.assertEqual([a["tipo"] for a in saem], ["resumo"])


class Segredos(unittest.TestCase):
    def test_token_nao_aparece_em_nada_gravado(self):
        e = vigia.estado_vazio()
        conferencias(e, [{"hub": "x"}, {"hub": "x"}])
        envio = EnvioFalso([(False, None, "190")])
        log = vigia.enviar_avisos(e, vigia.aplicar_teto(e, T0 + CINCO, 20), CFG, None, T0 + CINCO, envio)
        texto = json.dumps(e) + " ".join(log)
        self.assertNotIn(CFG["token"], texto)
        self.assertIn("token da Meta", e["conta"]["ultimoErro"]["resumo"])
        self.assertEqual(vigia.limpar_segredos("chave EAAabcdefghijklmnopqrstuvwxyz0123 e Bearer xyz"),
                         "chave [oculto] e [oculto]")

    def test_ler_env_nao_executa(self):
        with tempfile.TemporaryDirectory() as d:
            caminho = os.path.join(d, "whatsapp.env")
            with open(caminho, "w", encoding="utf-8") as f:
                f.write("# comentário\nWHATSAPP_TOKEN=abc\nWHATSAPP_DESTINO=+55 (94) 99103-5571\n"
                        "WHATSAPP_NUMERO_ID=$(rm -rf /)\n")
            env = vigia.ler_env(caminho)
            self.assertEqual(env["WHATSAPP_NUMERO_ID"], "$(rm -rf /)")
            self.assertEqual(vigia.config_whatsapp(env)["destino"], "5594991035571")
            self.assertIsNone(vigia.config_whatsapp({"WHATSAPP_TOKEN": "abc"}))

    def test_gravar_json_atomico(self):
        with tempfile.TemporaryDirectory() as d:
            caminho = os.path.join(d, "vigia.json")
            vigia.gravar_json(caminho, {"a": "ç"})
            self.assertEqual(vigia.ler_json(caminho), {"a": "ç"})
            self.assertEqual(os.listdir(d), ["vigia.json"])



class RespostaHttp:
    def __init__(self, status):
        self.status = status

    def __enter__(self):
        return self

    def __exit__(self, *a):
        return False


class WebhookFalso:
    def __init__(self, status=200):
        self.status = status
        self.pedidos = []

    def __call__(self, req, timeout=None):
        self.pedidos.append(req)
        if self.status is None:
            raise vigia.urllib.error.URLError("sem rede")
        if self.status >= 400:
            raise vigia.urllib.error.HTTPError(req.full_url, self.status, "erro", {}, None)
        return RespostaHttp(self.status)


ENV_TESTE = {"WHATSAPP_SEGREDO_APP": "segredo-do-app", "WHATSAPP_NUMERO_ID": "123", "WHATSAPP_DESTINO": "+55 94 99103-5571"}
QUATRO_E_DEZ = datetime(2026, 11, 29, 7, 10, tzinfo=timezone.utc)  # 4h10 em Brasília


class TesteDiarioTests(unittest.TestCase):
    """Spec 044: a vigia manda um 'ping-teste' assinado ao webhook e confere o arquivo do plug-in."""

    def test_sai_uma_vez_por_dia_depois_das_4h_assinado(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        self.assertEqual({}, vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ - timedelta(hours=1), web))
        self.assertEqual([], web.pedidos)  # 3h10: ainda não
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, web)
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ + CINCO, web)
        self.assertEqual(1, len(web.pedidos))
        req = web.pedidos[0]
        corpo = json.loads(req.data)
        msg = corpo["entry"][0]["changes"][0]["value"]["messages"][0]
        self.assertEqual(("teste-e2e-2026-11-29", "5594991035571", "ping-teste"), (msg["id"], msg["from"], msg["text"]["body"]))
        self.assertEqual(vigia.assinatura(req.data, "segredo-do-app"), req.get_header("X-hub-signature-256"))
        self.assertTrue(req.full_url.endswith("/whatsapp/webhook"))

    def test_pong_no_arquivo_nao_abre_incidente(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, web)
        arquivo = {"id": "teste-e2e-2026-11-29", "ok": True, "etapa": "resposta", "em": "x"}
        self.assertEqual({}, vigia.rodar_teste(estado, ENV_TESTE, arquivo, QUATRO_E_DEZ + CINCO, web))
        self.assertTrue(estado["testeDiario"]["conferido"])

    def test_sem_resposta_abre_e_o_dia_seguinte_fecha(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, web)
        ontem = {"id": "teste-e2e-2026-11-28", "ok": True}
        self.assertIn("o plug-in não respondeu", vigia.rodar_teste(estado, ENV_TESTE, ontem, QUATRO_E_DEZ + CINCO, web)[vigia.CHAVE_DO_TESTE])
        # Duas conferências seguidas abrem o incidente (como os outros da 041); depois, o resto do dia sem aviso novo.
        avisos = [vigia.avancar_estado(estado, vigia.rodar_teste(estado, ENV_TESTE, ontem, QUATRO_E_DEZ + n * CINCO, web),
                                       QUATRO_E_DEZ + n * CINCO) for n in (1, 2, 3, 4)]
        self.assertEqual([0, 1, 0, 0], [len(a) for a in avisos])
        self.assertEqual("aberto", estado["incidentes"][vigia.CHAVE_DO_TESTE]["estado"])
        # No dia seguinte o pedido sai, o motivo de ontem fica até a conferência, e o pong fecha.
        amanha = QUATRO_E_DEZ + timedelta(days=1)
        self.assertIn(vigia.CHAVE_DO_TESTE, vigia.rodar_teste(estado, ENV_TESTE, ontem, amanha, web))
        ok = {"id": "teste-e2e-2026-11-30", "ok": True}
        self.assertEqual({}, vigia.rodar_teste(estado, ENV_TESTE, ok, amanha + CINCO, web))

    def test_espera_90_segundos_antes_de_conferir(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, web)
        self.assertEqual({}, vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ + timedelta(seconds=30), web))
        self.assertFalse(estado["testeDiario"]["conferido"])

    def test_webhook_com_erro_ou_fora_da_rede(self):
        for status, motivo in ((401, "respondeu 401"), (None, "não respondeu")):
            estado = vigia.estado_vazio()
            problema = vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, WebhookFalso(status))
            self.assertIn(motivo, problema[vigia.CHAVE_DO_TESTE])

    def test_plugin_que_parou_no_meio(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        vigia.rodar_teste(estado, ENV_TESTE, None, QUATRO_E_DEZ, web)
        arquivo = {"id": "teste-e2e-2026-11-29", "ok": False, "etapa": "resposta"}
        self.assertIn("parou em resposta", vigia.rodar_teste(estado, ENV_TESTE, arquivo, QUATRO_E_DEZ + CINCO, web)[vigia.CHAVE_DO_TESTE])

    def test_sem_o_segredo_nao_roda_nem_abre_incidente(self):
        estado, web = vigia.estado_vazio(), WebhookFalso()
        estado["testeDiario"] = {"dia": "2026-11-28", "motivo": "antigo", "conferido": True}
        env = {k: v for k, v in ENV_TESTE.items() if k != "WHATSAPP_SEGREDO_APP"}
        self.assertEqual({}, vigia.rodar_teste(estado, env, None, QUATRO_E_DEZ, web))
        self.assertEqual({}, vigia.rodar_teste(estado, {**ENV_TESTE, "VIGIA_TESTE": "0"}, None, QUATRO_E_DEZ, web))
        self.assertEqual([], web.pedidos)
        self.assertNotIn("testeDiario", estado)


if __name__ == "__main__":
    unittest.main()
