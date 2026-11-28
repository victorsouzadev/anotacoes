#!/bin/sh
# Testes da leitura da lista de tetos (scripts/tetos.sh). Não precisam de Docker.
#   sh scripts/tests/tetos.test.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/.." && pwd)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
FALHAS=0

confere() { if [ "$2" = "$3" ]; then echo "ok   - $1"; else echo "FALHA - $1 (esperado '$3', veio '$2')"; FALHAS=$((FALHAS + 1)); fi; }

export NOTAS_TETOS_SO_FUNCOES=1
# shellcheck source=/dev/null
. "$RAIZ/tetos.sh"

printf '# comentário\nforge-api 192\n\nportainer 160 # pico de 90\nsem-numero abc\nmuito-baixo 8\ntres campos 64\n' > "$TMP/conf"
confere "só linhas válidas" "$(tetos_da_lista "$TMP/conf" | tr '\n' ';')" "forge-api 192;portainer 160;"
confere "a lista da VPS é válida" "$(tetos_da_lista "$RAIZ/tetos-vps.conf" | wc -l | tr -d ' ')" \
  "$(sed 's/#.*//' "$RAIZ/tetos-vps.conf" | grep -c '[a-z]')"

[ "$FALHAS" -eq 0 ] || { echo "$FALHAS falha(s)"; exit 1; }
echo "tetos: todos os testes passaram"
