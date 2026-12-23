#!/bin/sh
# Starts a fresh copy of the app with its own database, runs the browser tests, then removes it.
# It never touches the data of `make demo`. Extra arguments go to Playwright.
# Set SKIP_BUILD=1 to test an image that is already built as claimsdesk:local.
set -eu
cd "$(dirname "$0")/../.."
random() { LC_ALL=C tr -dc 'a-z2-9' </dev/urandom | head -c 24; }

export COMPOSE_PROJECT_NAME=claimsdesk-e2e PORT=8099
DB_OWNER_PASSWORD=$(random)
DB_APP_PASSWORD=$(random)
DEMO_PASSWORD=$(random)
# All tests share one address, so the limits would stop them.
SIGN_IN_PER_MINUTE=1000
REQUESTS_PER_MINUTE=10000
export DB_OWNER_PASSWORD DB_APP_PASSWORD DEMO_PASSWORD SIGN_IN_PER_MINUTE REQUESTS_PER_MINUTE

stop() { docker compose down --volumes --timeout 1 >/dev/null 2>&1; }
trap stop EXIT
stop
[ -n "${SKIP_BUILD:-}" ] || docker compose build
docker compose up --detach --wait app || { docker compose logs; exit 1; }
cd tests/e2e
npx playwright test "$@"
