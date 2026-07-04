#!/usr/bin/env bash
# One-command team setup for the WalletApp API backend.
#
# Usage:
#   ./setup.sh --team     Full bring-up: prereq checks, .env bootstrap,
#                          `docker compose up -d --build`, wait for
#                          /health/ready, print the URLs. (primary invocation)
#   ./setup.sh             Same as --team (default behavior).
#
# Idempotent: safe to re-run. Never overwrites an existing .env, and
# `docker compose up -d` is a no-op for already-running/up-to-date services.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

API_HEALTH_URL="http://localhost:18080/health/ready"
API_URL="http://localhost:18080"
SCALAR_URL="http://localhost:18080/scalar"
POLL_INTERVAL_SECONDS=5
POLL_TIMEOUT_SECONDS=180

log() { printf '%s\n' "$*"; }
err() { printf 'Error: %s\n' "$*" >&2; }

# --team is the documented primary invocation; running with no flags does
# the same full bring-up, so we just accept and ignore recognized flags.
for arg in "$@"; do
  case "$arg" in
    --team) ;;
    -h|--help)
      printf '%s\n' "Usage: $0 [--team]"
      printf '%s\n' "Brings up the full WalletApp API stack (Postgres, Redis, API) via Docker Compose."
      exit 0
      ;;
    *)
      err "Unknown argument: $arg"
      exit 1
      ;;
  esac
done

log "==> Checking prerequisites..."

if ! command -v docker >/dev/null 2>&1; then
  err "docker is not installed or not on PATH. Install Docker Desktop: https://www.docker.com/products/docker-desktop/"
  exit 1
fi

if ! docker info >/dev/null 2>&1; then
  err "Docker daemon is not reachable. Start Docker Desktop (or the docker service) and try again."
  exit 1
fi

if ! docker compose version >/dev/null 2>&1; then
  err "'docker compose' (v2 plugin) is not available. Update Docker Desktop / install the compose plugin."
  exit 1
fi

log "==> Prerequisites OK (docker + docker compose found, daemon reachable)."

if [ ! -f .env ]; then
  if [ ! -f .env.example ]; then
    err ".env.example not found next to setup.sh — cannot bootstrap .env."
    exit 1
  fi
  cp .env.example .env
  log "==> Created .env from .env.example."
  log "    Fill in real PayPal sandbox credentials in .env for PayPal features to work."
  log "    (The stack will still boot healthy with the placeholder defaults.)"
else
  log "==> .env already exists, leaving it untouched."
fi

log "==> Building and starting the stack (docker compose up -d --build)..."
docker compose up -d --build

log "==> Waiting for API readiness at ${API_HEALTH_URL} (timeout ${POLL_TIMEOUT_SECONDS}s)..."
elapsed=0
ready=false
while [ "$elapsed" -lt "$POLL_TIMEOUT_SECONDS" ]; do
  status="$(curl -s -o /dev/null -w '%{http_code}' "$API_HEALTH_URL" || true)"
  if [ "$status" = "200" ]; then
    ready=true
    break
  fi
  sleep "$POLL_INTERVAL_SECONDS"
  elapsed=$((elapsed + POLL_INTERVAL_SECONDS))
  log "    ...still waiting (${elapsed}s elapsed, last status: ${status:-none})"
done

if [ "$ready" != "true" ]; then
  err "API did not become ready within ${POLL_TIMEOUT_SECONDS}s."
  err "Check the logs with: docker compose logs -f api"
  exit 1
fi

log ""
log "==> WalletApp API is up and healthy."
log "    API:      ${API_URL}"
log "    Scalar:   ${SCALAR_URL}"
log "    Health:   ${API_HEALTH_URL}"
