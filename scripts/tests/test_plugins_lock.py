"""Testes do scripts/plugins-lock.py e dos gatilhos manuais (spec 040, T018, T020 e T029):
  python3 -m unittest discover -s scripts/tests -p 'test_*.py'
"""
import difflib
import glob
import importlib.util
import os
import re
import tempfile
import unittest

AQUI = os.path.dirname(__file__)
_spec = importlib.util.spec_from_file_location("plugins_lock", os.path.join(AQUI, "..", "plugins-lock.py"))
pl = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(pl)

LOCK = """# Plug-ins do hub (spec 029). Uma linha por plug-in:
#   id: imagem@versão
# exemplo: ghcr.io/victorsouzadev/hub-exemplo@0000000
cerebro: ghcr.io/victorsouzadev/hub-cerebro@8b3590e
treino: ghcr.io/victorsouzadev/hub-treino@25011aa
# dieta: ghcr.io/victorsouzadev/hub-dieta@aacb43b
"""


def mudancas(antes, depois):
    """Linhas removidas e acrescentadas entre os dois textos."""
    d = [l for l in difflib.ndiff(antes.splitlines(), depois.splitlines()) if l[:1] in "+-"]
    return [l for l in d if l.startswith("-")], [l for l in d if l.startswith("+")]


class Aplicar(unittest.TestCase):
    def test_ligar_um_id_novo_acrescenta_uma_linha_no_fim(self):
        novo = pl.aplicar(LOCK, "ligar", "devocional", "cb96cfe")
        self.assertEqual(novo, LOCK + "devocional: ghcr.io/victorsouzadev/hub-devocional@cb96cfe\n")

    def test_ligar_um_desligado_descomenta_com_a_versao_pedida(self):
        novo = pl.aplicar(LOCK, "ligar", "dieta", "1234567", antes="aacb43b")
        saiu, entrou = mudancas(LOCK, novo)
        self.assertEqual(saiu, ["- # dieta: ghcr.io/victorsouzadev/hub-dieta@aacb43b"])
        self.assertEqual(entrou, ["+ dieta: ghcr.io/victorsouzadev/hub-dieta@1234567"])

    def test_versao_troca_so_o_commit(self):
        novo = pl.aplicar(LOCK, "versao", "treino", "abcdef1", antes="25011aa")
        saiu, entrou = mudancas(LOCK, novo)
        self.assertEqual(len(saiu), 1)
        self.assertEqual(entrou, ["+ treino: ghcr.io/victorsouzadev/hub-treino@abcdef1"])

    def test_desligar_comenta_a_linha_e_mantem_a_versao(self):
        novo = pl.aplicar(LOCK, "desligar", "cerebro", antes="8b3590e")
        saiu, entrou = mudancas(LOCK, novo)
        self.assertEqual(saiu, ["- cerebro: ghcr.io/victorsouzadev/hub-cerebro@8b3590e"])
        self.assertEqual(entrou, ["+ # cerebro: ghcr.io/victorsouzadev/hub-cerebro@8b3590e"])

    def test_comentarios_e_final_crlf_ficam(self):
        crlf = LOCK.replace("\n", "\r\n")
        novo = pl.aplicar(crlf, "versao", "treino", "abcdef1")
        self.assertNotIn("\n", novo.replace("\r\n", ""))
        self.assertTrue(novo.startswith("# Plug-ins do hub (spec 029)"))
        self.assertTrue(novo.endswith("\r\n"))
        self.assertEqual(novo.count("\r\n"), crlf.count("\r\n"))

    def test_imagem_vem_do_id_e_do_dono(self):
        novo = pl.aplicar("", "ligar", "notas", "18be694", dono="outro")
        self.assertEqual(novo, "notas: ghcr.io/outro/hub-notas@18be694")

    def test_entradas_invalidas(self):
        for args in [("ligar", "Notas", "18be694"), ("ligar", "notas", "18BE694"), ("ligar", "notas", "18be69"),
                     ("ligar", "x", "18be694"), ("ligar", "notas;rm", "18be694"), ("desligar", "notas", "18be694"),
                     ("apagar", "notas", "18be694")]:
            with self.subTest(args=args), self.assertRaises(ValueError):
                pl.aplicar(LOCK, *args)

    def test_recusas_quando_o_registro_nao_esta_como_a_revisao_viu(self):
        casos = [
            ("versao", "treino", "abcdef1", "1111111"),   # versão de antes diferente
            ("ligar", "treino", "abcdef1", None),         # já ligado
            ("desligar", "dieta", None, None),            # já desligado
            ("versao", "dieta", "abcdef1", None),         # desligado
            ("versao", "treino", "25011aa", None),        # a mesma versão
            ("desligar", "naoexiste", None, None),        # fora do registro
            ("ligar", "notas", "abcdef1", "1111111"),     # novo, mas a revisão viu uma versão
        ]
        for acao, id_, versao, antes in casos:
            with self.subTest(acao=acao, id=id_), self.assertRaises(pl.Recusa):
                pl.aplicar(LOCK, acao, id_, versao, antes)

    def test_id_ligado_duas_vezes_e_recusado(self):
        duplo = LOCK + "treino: ghcr.io/victorsouzadev/hub-treino@1234567\n"
        with self.assertRaises(pl.Recusa):
            pl.aplicar(duplo, "versao", "treino", "abcdef1")

    # T029 (entrega 3): trocar, desligar e religar, sempre uma linha só.
    def test_desligar_e_religar_voltam_ao_mesmo_texto(self):
        desligado = pl.aplicar(LOCK, "desligar", "treino", antes="25011aa")
        religado = pl.aplicar(desligado, "ligar", "treino", "25011aa", antes="25011aa")
        self.assertEqual(religado, LOCK)

    def test_voltar_para_a_versao_anterior_e_uma_troca_comum(self):
        nova = pl.aplicar(LOCK, "versao", "cerebro", "abcdef1", antes="8b3590e")
        voltou = pl.aplicar(nova, "versao", "cerebro", "8b3590e", antes="abcdef1")
        self.assertEqual(voltou, LOCK)

    def test_cada_acao_muda_uma_linha_so(self):
        for acao, id_, versao, antes in [("ligar", "dieta", "abcdef1", "aacb43b"), ("versao", "cerebro", "abcdef1", "8b3590e"),
                                         ("desligar", "treino", None, "25011aa"), ("ligar", "nova", "abcdef1", None)]:
            with self.subTest(acao=acao):
                saiu, entrou = mudancas(LOCK, pl.aplicar(LOCK, acao, id_, versao, antes))
                self.assertLessEqual(len(saiu), 1)
                self.assertEqual(len(entrou), 1)


class Linha(unittest.TestCase):
    def test_grava_o_arquivo_e_devolve_os_codigos(self):
        with tempfile.TemporaryDirectory() as d:
            arq = os.path.join(d, "plugins.lock")
            with open(arq, "w", encoding="utf-8", newline="") as f:
                f.write(LOCK)
            self.assertEqual(pl.main(["versao", "treino", "abcdef1", "--antes", "25011aa", "--arquivo", arq]), 0)
            with open(arq, encoding="utf-8", newline="") as f:
                self.assertIn("hub-treino@abcdef1", f.read())
            self.assertEqual(pl.main(["versao", "treino", "abcdef1", "--antes", "25011aa", "--arquivo", arq]), 3)
            self.assertEqual(pl.main(["ligar", "Treino", "abcdef1", "--arquivo", arq]), 2)


class GatilhosManuais(unittest.TestCase):
    """T020: o token de disparo do painel alcança qualquer workflow com gatilho manual; a lista é fechada."""

    PERMITIDOS = {"ci.yml", "pacotes.yml", "plugins-lock.yml"}

    def test_so_os_workflows_permitidos_tem_gatilho_manual(self):
        pasta = os.path.join(AQUI, "..", "..", ".github", "workflows")
        com_gatilho = set()
        for arq in glob.glob(os.path.join(pasta, "*.yml")) + glob.glob(os.path.join(pasta, "*.yaml")):
            with open(arq, encoding="utf-8") as f:
                if re.search(r"^\s*workflow_dispatch\s*:", f.read(), re.M):
                    com_gatilho.add(os.path.basename(arq))
        self.assertEqual(com_gatilho - self.PERMITIDOS, set(), "workflow novo com gatilho manual: revise o token de disparo")
        self.assertIn("plugins-lock.yml", com_gatilho)


if __name__ == "__main__":
    unittest.main()
