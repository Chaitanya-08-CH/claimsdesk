#!/bin/sh
# Writes .env with random passwords. Leaves an existing file alone.
set -eu
[ -e .env ] && exit 0
random() { LC_ALL=C tr -dc 'a-hjkmnp-z2-9' </dev/urandom | head -c "$1"; }
umask 077
cat >.env <<EOF
DB_OWNER_PASSWORD=$(random 32)
DB_APP_PASSWORD=$(random 32)
DEMO_PASSWORD=demo-$(random 4)-$(random 4)-$(random 4)
PORT=8080
EOF
