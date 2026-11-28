#!/bin/sh
# Limpeza diária da VPS: cache de build e imagens sem uso do Docker, logs grandes dos contêineres,
# journal do systemd e cache do apt. Agendar via cron na VPS (depois do backup das 4h):
#   30 4 * * * /opt/notas-vps/scripts/limpeza.sh >> /var/log/notas-limpeza.log 2>&1
# Nunca apaga contêiner, volume, nada de data/ nem backup. Das imagens dos plug-ins ficam a que está no
# ar e a anterior do estado.json: o deployer volta para a anterior sem baixar de novo.
set -eu

BASE="${BASE_DIR:-/opt/notas-vps}"
ESTADO="${NOTAS_ESTADO_PLUGINS:-$BASE/data/plugins/estado.json}"
LOCK_PLUGINS="${NOTAS_PLUGINS_LOCK:-$BASE/plugins.lock}"
# Imagens que a limpeza pode apagar: só as dos plug-ins do hub. As de outros projetos da VPS ficam.
PREFIXO_PLUGINS="${NOTAS_PREFIXO_PLUGINS:-ghcr.io/victorsouzadev/hub-}"
LOG_MAX_MB="${NOTAS_LOG_MAX_MB:-100}"
LOG_MANTER_LINHAS="${NOTAS_LOG_MANTER_LINHAS:-5000}"
CORTADOS="${NOTAS_LOGS_CORTADOS:-/var/log/notas-limpeza}"
JOURNAL_MAX="${NOTAS_JOURNAL_MAX:-300M}"
TRAVA="${NOTAS_LIMPEZA_TRAVA:-/run/notas-limpeza.lock}"

# Imagens a manter (repositorio:tag, uma por linha), a partir do estado.json do deployer e do plugins.lock.
# manter_do_estado <estado.json> <plugins.lock>
manter_do_estado() {
  jq -r 'to_entries[] | .value | (.Imagem // .imagem) as $i
         | [(.Versao // .versao), (.VersaoAnterior // .versaoAnterior)][] | select(. != null) | "\($i):\(.)"' "$1" || return 1
  # Linha do lock: "id: imagem@versao"; comentário e linha vazia ficam de fora.
  [ -f "$2" ] && sed -n 's/^[a-z0-9-]*:[[:space:]]*\([^@[:space:]]*\)@\([0-9a-zA-Z._-]*\).*/\1:\2/p' "$2"
  return 0
}

# Imagens de plug-in que sobram: começam pelo prefixo e não estão na lista de manter.
# imagens_sobrando <arquivo com repositorio:tag> <arquivo manter> <prefixo>
imagens_sobrando() {
  awk -v p="$3" 'NR == FNR { m[$0] = 1; next } index($0, p) == 1 && !($0 in m)' "$2" "$1"
}

# Logs json dos contêineres maiores que N MB: guarda as últimas linhas em gzip e zera o arquivo.
# cortar_log <arquivo> <nome> <pasta dos cortados> <linhas a guardar>
cortar_log() {
  mkdir -p "$3"
  tail -n "$4" "$1" | gzip > "$3/$2-$(date +%Y%m%d-%H%M).log.gz"
  truncate -s 0 "$1"
}

espaco_livre() { df -h / | awk 'NR == 2 { print $4 " livres de " $2 " (" $5 " usado)" }'; }

principal() {
  exec 9>"$TRAVA"
  flock -n 9 || { echo "Outra limpeza está rodando; saindo."; return 0; }
  echo "== $(date '+%Y-%m-%d %H:%M') limpeza; antes: $(espaco_livre)"

  # Cache de build: nada mais compila na VPS, então ele só cresce (24 GB em 2026-11-28).
  docker builder prune -af --filter until=24h | tail -1

  # Camadas soltas (sem nome), de qualquer projeto: nada as usa.
  docker image prune -f | tail -1

  # Versões antigas dos plug-ins. Sem estado.json legível, não mexe em nenhuma.
  tmp=$(mktemp -d)
  if [ -s "$ESTADO" ] && manter_do_estado "$ESTADO" "$LOCK_PLUGINS" > "$tmp/manter" 2>/dev/null; then
    docker ps -a --format '{{.Image}}' >> "$tmp/manter"
    docker images --format '{{.Repository}}:{{.Tag}}' > "$tmp/imagens"
    imagens_sobrando "$tmp/imagens" "$tmp/manter" "$PREFIXO_PLUGINS" > "$tmp/apagar"
    while read -r img; do
      docker rmi "$img" >/dev/null 2>&1 && echo "imagem apagada: $img" || echo "imagem em uso, ficou: $img"
    done < "$tmp/apagar"
  else
    echo "Aviso: $ESTADO ausente ou inválido; imagens dos plug-ins não foram tocadas."
  fi
  rm -rf "$tmp"

  # Logs dos contêineres (o Docker daqui não tem max-size; ver DEPLOY.md).
  docker ps -aq | while read -r id; do
    info=$(docker inspect --format '{{.Name}} {{.LogPath}}' "$id" 2>/dev/null) || continue
    nome=${info%% *}; nome=${nome#/}; arq=${info#* }
    [ -f "$arq" ] || continue
    mb=$(du -m "$arq" | cut -f1)
    if [ "$mb" -ge "$LOG_MAX_MB" ]; then
      cortar_log "$arq" "$nome" "$CORTADOS" "$LOG_MANTER_LINHAS"
      echo "log cortado: $nome ($mb MB; últimas $LOG_MANTER_LINHAS linhas em $CORTADOS)"
    fi
  done
  [ -d "$CORTADOS" ] && find "$CORTADOS" -maxdepth 1 -type f -name '*.log.gz' -mtime +30 -delete

  command -v journalctl >/dev/null && journalctl --vacuum-size="$JOURNAL_MAX" 2>&1 | tail -1
  command -v apt-get >/dev/null && apt-get clean

  echo "== depois: $(espaco_livre)"
}

# Os testes carregam só as funções (scripts/tests/limpeza.test.sh).
[ "${NOTAS_LIMPEZA_SO_FUNCOES:-}" = "1" ] || principal
