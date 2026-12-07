#!/usr/bin/env bash
# Loads the synthetic demo / test dataset db/testdata/T001 into the local database, gives the demo users the password
# SMARTSPARE_DEMO_USER_PASSWORD (any value you choose in .env; issue #7), then runs the forecasting pipeline in the single
# host (SMARTSPARE_API_PASSWORD, SMARTSPARE_JOBS_PASSWORD; build it first) and the demo decisions (T002), as "Load demo
# data" does (STAGE_8_PLAN 15.37).
#   db/scripts/load_testdata.sh            2,000 SKUs (~30 s, the pipeline about 2 minutes more)
#   db/scripts/load_testdata.sh 20000      BA scale for load tests
# Connects as smartspare_migrator; credentials come from .env (see .env.example).
# Needs psql and the .NET SDK. T001 stores only random placeholder hashes (no password in Git);
# `MigrationRunner set-demo-passwords` then hashes the chosen password with the application's settings.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
source "$ROOT/scripts/env.sh"
connect_as_migrator
require_env SMARTSPARE_DEMO_USER_PASSWORD
require_env SMARTSPARE_API_PASSWORD
require_env SMARTSPARE_JOBS_PASSWORD
psql -X -q -v ON_ERROR_STOP=1 -v parts="${1:-2000}" -f "$ROOT/testdata/T001__demo_dataset.sql"

# The password goes through the environment, not the command line (process list).
Migrations__ConnectionString="Host=$PGHOST;Port=${PGPORT:-5432};Database=$PGDATABASE;Username=$PGUSER;Password=$PGPASSWORD" \
  dotnet run --project "$ROOT/../src/Bootstrapper/SmartSpare.MigrationRunner" -- set-demo-passwords

# The forecasting pipeline (demand publish, training, forecast run) and the demo decisions on its recommendations.
SERVER="Host=$PGHOST;Port=${PGPORT:-5432};Database=$PGDATABASE"
# env, because the jobs connection's name has a hyphen, which a shell variable cannot.
env "ConnectionStrings__smartspare=$SERVER;Username=smartspare_api;Password=$SMARTSPARE_API_PASSWORD" \
    "ConnectionStrings__smartspare-jobs=$SERVER;Username=smartspare_jobs;Password=$SMARTSPARE_JOBS_PASSWORD" \
  dotnet run --project "$ROOT/../src/Bootstrapper/SmartSpare.Host" --no-build -- --demo-pipeline
psql -X -q -v ON_ERROR_STOP=1 -f "$ROOT/testdata/T002__demo_decisions.sql"
