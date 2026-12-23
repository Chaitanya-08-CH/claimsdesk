#!/bin/sh
# Runs once, when the database is first created. The web app gets its own account;
# the migrate step decides what that account may do.
set -eu
psql --set ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  --set password="$APP_PASSWORD" <<'SQL'
CREATE ROLE claimsdesk_app LOGIN PASSWORD :'password';
SQL
