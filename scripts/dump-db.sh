#!/usr/bin/env bash
# Writes a PostgreSQL dump of the running compose database to docs/db/scraper.sql.gz (schema + data, no roles, no secrets).
# Usage: scripts/dump-db.sh   (the stack must be up; the password is read inside the container, not from this repo)
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p docs/db
docker compose exec -T postgres sh -c 'pg_dump --no-owner --no-privileges -U "$POSTGRES_USER" "$POSTGRES_DB"' | gzip > docs/db/scraper.sql.gz
echo "Wrote docs/db/scraper.sql.gz"
