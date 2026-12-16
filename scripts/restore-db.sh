#!/usr/bin/env bash
# Restores db/dump.sql.gz (written by scripts/dump-db.sh) into the compose PostgreSQL.
#
#   scripts/restore-db.sh                      restore into the stack's own database (replaces it), re-seed the users, restart api and worker
#   scripts/restore-db.sh --database scratch   restore into a separate database "scratch" and leave the stack alone (a test; add --drop-after to remove it again)
#   scripts/restore-db.sh --file other.sql.gz  use another dump
#
# The database user and name are read INSIDE the postgres container from its own environment (POSTGRES_USER, POSTGRES_DB, which compose
# took from .env). No credential is read, printed or stored by this script. The stack must be up (docker compose up -d).
#
# The dump has the schema and all rows except users and refresh_tokens (no password hashes or tokens are exported), so after a full
# restore the migrator is run once more: it seeds the admin and viewer accounts from SEED_* in .env.
set -euo pipefail
cd "$(dirname "$0")/.."

file="db/dump.sql.gz"
scratch=""
drop_after=0
while [ $# -gt 0 ]; do
  case "$1" in
    --file) file="${2:?--file needs a path}"; shift 2 ;;
    --database) scratch="${2:?--database needs a name}"; shift 2 ;;
    --drop-after) drop_after=1; shift ;;
    -h|--help) sed -n '2,13p' "$0"; exit 0 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

[ -f "$file" ] || { echo "Dump not found: $file" >&2; exit 1; }
if [ -n "$scratch" ] && ! printf '%s' "$scratch" | grep -Eq '^[a-z_][a-z0-9_]{0,40}$'; then
  echo "--database must be lower-case letters, digits and underscores." >&2; exit 2
fi

# Runs psql as the container's own database user. $1 = database, the SQL comes on stdin.
psql_in() { docker compose exec -T postgres sh -c "psql -v ON_ERROR_STOP=1 -q -At -U \"\$POSTGRES_USER\" -d '$1'"; }
# Resolves the target database name inside the container (never printed).
target_db() { docker compose exec -T postgres sh -c 'printf %s "$POSTGRES_DB"'; }

target="${scratch:-$(target_db)}"
[ -n "$target" ] || { echo "Could not read POSTGRES_DB from the postgres container. Is the stack up?" >&2; exit 1; }

if [ -z "$scratch" ]; then
  echo "Stopping api and worker so nothing writes during the restore..."
  docker compose stop api worker >/dev/null 2>&1 || true
fi

echo "Recreating the target database..."
printf 'DROP DATABASE IF EXISTS "%s" WITH (FORCE);\nCREATE DATABASE "%s";\n' "$target" "$target" | psql_in postgres

echo "Restoring $file (this takes a minute)..."
gunzip -c "$file" | psql_in "$target" >/dev/null

echo "Row counts:"
for t in pages page_versions page_chunks chunk_embeddings kg_node kg_edge kg_evidence ai_usage ai_cache; do
  n=$(printf 'SELECT count(*) FROM %s;\n' "$t" | psql_in "$target")
  printf '  %-18s %s\n' "$t" "$n"
done
echo "(ai_cache is restored empty by design: the dump holds its schema only.)"

if [ -z "$scratch" ]; then
  echo "Seeding the admin and viewer accounts (the dump has no users)..."
  docker compose run --rm migrator >/dev/null
  docker compose up -d api worker >/dev/null
  echo "Done. The api is starting on its usual port."
elif [ "$drop_after" -eq 1 ]; then
  printf 'DROP DATABASE "%s" WITH (FORCE);\n' "$target" | psql_in postgres
  echo "Scratch database dropped."
fi
