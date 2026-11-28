#!/bin/sh
# Testes da limpeza da VPS (scripts/limpeza.sh). Não precisam de Docker: só as funções puras.
#   sh scripts/tests/limpeza.test.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/.." && pwd)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
FALHAS=0

ok()    { echo "ok   - $1"; }
falha() { echo "FALHA - $1"; FALHAS=$((FALHAS + 1)); }
confere() { if [ "$2" = "$3" ]; then ok "$1"; else falha "$1 (esperado '$3', veio '$2')"; fi; }

export NOTAS_LIMPEZA_SO_FUNCOES=1
# shellcheck source=/dev/null
. "$RAIZ/limpeza.sh"

R=ghcr.io/victorsouzadev
cat > "$TMP/estado.json" <<EOF
{
  "cerebro": { "Id": "cerebro", "Imagem": "$R/hub-cerebro", "Versao": "8b3590e", "VersaoAnterior": "9474729" },
  "anotacao": { "Id": "anotacao", "Imagem": "$R/hub-anotacao", "Versao": "44e5029", "VersaoAnterior": null }
}
EOF
cat > "$TMP/plugins.lock" <<EOF
# comentário: exemplo: $R/hub-exemplo@0000000
cerebro: $R/hub-cerebro@8b3590e
notas: $R/hub-notas@18be694
EOF

manter_do_estado "$TMP/estado.json" "$TMP/plugins.lock" | sort > "$TMP/manter"
confere "manter: versão no ar, anterior e o lock" "$(tr '\n' ' ' < "$TMP/manter")" \
  "$R/hub-anotacao:44e5029 $R/hub-cerebro:8b3590e $R/hub-cerebro:8b3590e $R/hub-cerebro:9474729 $R/hub-notas:18be694 "

cat > "$TMP/imagens" <<EOF
$R/hub-cerebro:8b3590e
$R/hub-cerebro:9474729
$R/hub-cerebro:fb84a0b
$R/hub-cerebro:e6570d4
$R/hub-anotacao:44e5029
$R/hub-notas:18be694
$R/hub-notas:9b424ac
$R/outro-projeto:velho
convite-vps-api:latest
postgres:17-alpine
EOF
imagens_sobrando "$TMP/imagens" "$TMP/manter" "$R/hub-" > "$TMP/apagar"
confere "apaga só versões velhas de plug-in" "$(tr '\n' ' ' < "$TMP/apagar")" \
  "$R/hub-cerebro:fb84a0b $R/hub-cerebro:e6570d4 $R/hub-notas:9b424ac "

: > "$TMP/vazio"
imagens_sobrando "$TMP/vazio" "$TMP/manter" "$R/hub-" > "$TMP/apagar"
confere "sem imagens, nada a apagar" "$(wc -l < "$TMP/apagar" | tr -d ' ')" "0"

echo '{ invalido' > "$TMP/ruim.json"
if manter_do_estado "$TMP/ruim.json" "$TMP/plugins.lock" > /dev/null 2>&1; then
  falha "estado inválido devolve erro"
else
  ok "estado inválido devolve erro (a limpeza não toca nas imagens)"
fi

seq 1 50 | sed 's/^/{"log":"linha /; s/$/"}/' > "$TMP/c-json.log"
cortar_log "$TMP/c-json.log" "notas-api" "$TMP/cortados" 10
confere "log zerado" "$(wc -c < "$TMP/c-json.log" | tr -d ' ')" "0"
confere "guarda as últimas linhas" "$(gzip -dc "$TMP"/cortados/notas-api-*.log.gz | wc -l | tr -d ' ')" "10"
confere "última linha guardada" "$(gzip -dc "$TMP"/cortados/notas-api-*.log.gz | tail -1)" '{"log":"linha 50"}'

[ "$FALHAS" -eq 0 ] || { echo "$FALHAS falha(s)"; exit 1; }
echo "limpeza: todos os testes passaram"
