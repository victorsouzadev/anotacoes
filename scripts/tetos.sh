#!/bin/sh
# Teto de memória dos contêineres que não são do hub (projetos de fora na mesma VPS), que vêm de
# compose próprios sem mem_limit. O "docker update" se perde quando o projeto recria o contêiner,
# então esta rotina reaplica a cada 15 min. Agendar via cron na VPS:
#   */15 * * * * [ -x /opt/notas-vps/scripts/tetos.sh ] && /opt/notas-vps/scripts/tetos.sh >> /var/log/notas-tetos.log 2>&1
# Lista: scripts/tetos-vps.conf ("contêiner megabytes", uma por linha). Contêiner ausente é ignorado.
set -eu

CONF="${NOTAS_TETOS_CONF:-$(cd "$(dirname "$0")" && pwd)/tetos-vps.conf}"

# Linhas válidas do arquivo, sem comentário: "nome mb".
# tetos_da_lista <arquivo>
tetos_da_lista() {
  sed 's/#.*//' "$1" | awk 'NF == 2 && $2 ~ /^[0-9]+$/ && $2 >= 32 { print $1, $2 }'
}

principal() {
  tetos_da_lista "$CONF" | while read -r nome mb; do
    atual=$(docker inspect --format '{{.HostConfig.Memory}}' "$nome" 2>/dev/null) || continue
    [ "$atual" = "$((mb * 1048576))" ] && continue
    docker update --memory "${mb}m" --memory-swap "$((mb * 2))m" "$nome" >/dev/null \
      && echo "$(date '+%Y-%m-%d %H:%M') teto de $nome: ${mb}m (antes: $((atual / 1048576))m; 0 = sem teto)"
  done
}

[ "${NOTAS_TETOS_SO_FUNCOES:-}" = "1" ] || principal
