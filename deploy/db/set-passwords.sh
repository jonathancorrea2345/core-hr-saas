#!/bin/sh
# Runs once, when the database volume is first created.
set -eu

psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    -v migrator="$COREHR_MIGRATOR_PASSWORD" -v app="$COREHR_APP_PASSWORD" <<'SQL'
ALTER ROLE corehr_migrator PASSWORD :'migrator';
ALTER ROLE corehr_app PASSWORD :'app';
SQL
