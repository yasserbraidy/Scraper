#!/usr/bin/env bash
# Writes a plain-SQL PostgreSQL dump of the running compose database to db/dump.sql.gz (schema + data, no roles). It is gzipped because
# the plain SQL is above GitHub's 100 MB file limit once the AI tables (embeddings, cache) are filled.
# Rows of `users` and `refresh_tokens` (password hashes, tokens) are NOT dumped; their tables are. The DATA of `ai_cache` (the model-response cache, the largest
# table) is not dumped either, only its schema, to keep the file well under GitHub's 100 MB limit; an empty cache only means that repeated
# questions and unchanged pages are paid for once more. Restore with:
#   createdb scraper && gunzip -c db/dump.sql.gz | psql scraper      (the pgvector extension must be available)
# Usage: scripts/dump-db.sh   (the stack must be up; the DB credentials are read inside the container, not from this repo)
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p db
docker compose exec -T postgres sh -c 'pg_dump --no-owner --no-privileges --exclude-table-data=users --exclude-table-data=refresh_tokens --exclude-table-data=ai_cache -U "$POSTGRES_USER" "$POSTGRES_DB"' | gzip -9 > db/dump.sql.gz
echo "Wrote db/dump.sql.gz ($(wc -c < db/dump.sql.gz) bytes)"
