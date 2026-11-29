#!/usr/bin/env python3
"""Muda uma linha do plugins.lock (spec 040, contracts/workflow.md). Só a biblioteca padrão.

  python3 scripts/plugins-lock.py ligar    <id> <versao> [--antes <versao>]   # acrescenta ou descomenta
  python3 scripts/plugins-lock.py versao   <id> <versao> [--antes <versao>]   # troca o commit da linha ligada
  python3 scripts/plugins-lock.py desligar <id>          [--antes <versao>]   # comenta a linha ligada

A imagem é sempre ghcr.io/<dono>/hub-<id> (dono: --dono, padrão victorsouzadev). Comentários, as outras linhas e o
final de linha (LF ou CRLF) ficam como estão. Sai com 2 para entrada inválida e 3 quando o registro não está como a
revisão viu (--antes) ou a ação não cabe (desligar o que já está desligado, por exemplo).
"""
import argparse
import re
import sys

ID = re.compile(r"^[a-z][a-z0-9-]{1,30}$")
VERSAO = re.compile(r"^[0-9a-f]{7}$")


class Recusa(Exception):
    """A ação não cabe no registro como ele está."""


def _entrada(linha, id_):
    """(ativa, versao) se a linha é do id, ligada ou comentada; senão None."""
    m = re.match(r"^(#\s*)?" + re.escape(id_) + r":\s*(\S+)@([0-9a-f]+)\s*$", linha)
    if not m:
        return None
    return (m.group(1) is None, m.group(3))


def aplicar(texto, acao, id_, versao=None, antes=None, dono="victorsouzadev"):
    """Devolve o texto novo do plugins.lock com uma linha só mudada (ou acrescentada)."""
    if not ID.match(id_ or ""):
        raise ValueError("id inválido")
    if acao in ("ligar", "versao"):
        if not VERSAO.match(versao or ""):
            raise ValueError("versão inválida")
    elif acao == "desligar":
        if versao:
            raise ValueError("desligar não leva versão")
    else:
        raise ValueError("ação inválida")
    if antes and not VERSAO.match(antes):
        raise ValueError("versão de antes inválida")

    fim = "\r\n" if "\r\n" in texto else "\n"
    termina_com_fim = texto.endswith("\n")
    linhas = texto.split(fim) if texto else []
    if termina_com_fim:
        linhas = linhas[:-1]

    achadas = [(i, e) for i, e in ((i, _entrada(l, id_)) for i, l in enumerate(linhas)) if e is not None]
    ativas = [(i, e) for i, e in achadas if e[0]]
    if len(ativas) > 1:
        raise Recusa("o id aparece ligado em mais de uma linha")
    atual = ativas[0] if ativas else (achadas[-1] if achadas else None)
    versao_atual = atual[1][1] if atual else None
    if antes and versao_atual != antes:
        raise Recusa("o registro mudou desde a revisão")
    if not antes and acao != "ligar" and atual is None:
        raise Recusa("o id não está no registro")

    linha_nova = f"{id_}: ghcr.io/{dono}/hub-{id_}@{versao}" if versao else None
    if acao == "ligar":
        if ativas:
            raise Recusa("o id já está ligado")
        if atual is None:
            linhas.append(linha_nova)
        else:
            linhas[atual[0]] = linha_nova
    elif acao == "versao":
        if not ativas:
            raise Recusa("o id está desligado")
        if versao_atual == versao:
            raise Recusa("a versão já é essa")
        linhas[ativas[0][0]] = linha_nova
    else:
        if not ativas:
            raise Recusa("o id já está desligado")
        linhas[ativas[0][0]] = "# " + linhas[ativas[0][0]]

    return fim.join(linhas) + (fim if termina_com_fim else "")


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    p.add_argument("acao", choices=["ligar", "versao", "desligar"])
    p.add_argument("id")
    p.add_argument("versao", nargs="?", default="")
    p.add_argument("--antes", default="")
    p.add_argument("--arquivo", default="plugins.lock")
    p.add_argument("--dono", default="victorsouzadev")
    a = p.parse_args(argv)
    try:
        with open(a.arquivo, encoding="utf-8", newline="") as f:
            texto = f.read()
        novo = aplicar(texto, a.acao, a.id, a.versao or None, a.antes or None, a.dono)
    except ValueError as e:
        print(f"plugins-lock: {e}", file=sys.stderr)
        return 2
    except Recusa as e:
        print(f"plugins-lock: {e}", file=sys.stderr)
        return 3
    with open(a.arquivo, "w", encoding="utf-8", newline="") as f:
        f.write(novo)
    print(f"plugins-lock: {a.acao} {a.id} {a.versao}".rstrip())
    return 0


if __name__ == "__main__":
    sys.exit(main())
