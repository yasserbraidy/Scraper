#!/usr/bin/env bash
# Writes a plain-SQL PostgreSQL dump of the running compose database to db/dump.sql (schema + data, no roles).
# Rows of `users` and `refresh_tokens` (password hashes, tokens) are NOT dumped; their tables are. Restore with:
#   createdb scraper && psql scraper < db/dump.sql      (the pgvector extension must be available)
# Usage: scripts/dump-db.sh   (the stack must be up; the DB credentials are read inside the container, not from this repo)
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p db
docker compose exec -T postgres sh -c 'pg_dump --no-owner --no-privileges --exclude-table-data=users --exclude-table-data=refresh_tokens -U "$POSTGRES_USER" "$POSTGRES_DB"' > db/dump.sql
echo "Wrote db/dump.sql ($(wc -c < db/dump.sql) bytes)"
