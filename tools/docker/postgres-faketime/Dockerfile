# PostgreSQL 17 whose clock can be moved (libfaketime), for tools/demo_dates.sh: the demo dataset (T001) is loaded
# "on" other days to prove it does not depend on the date it runs (STAGE_7_PLAN 12.1, 1 December 2026).
# Only the running server is preloaded: with libfaketime in every process the image's entrypoint and initdb hang. A
# wrapper replaces the postgres binary and preloads it unless initdb runs it in bootstrap or single-user mode. The
# server reads the offset from /tmp/faketime (libfaketime syntax, e.g. "+7d" or "@2027-01-02 10:00:00").
FROM postgres:17
RUN apt-get update \
 && apt-get install -y --no-install-recommends libfaketime \
 && rm -rf /var/lib/apt/lists/* \
 && echo "+0d" > /tmp/faketime && chmod 666 /tmp/faketime \
 && mv /usr/lib/postgresql/17/bin/postgres /usr/lib/postgresql/17/bin/postgres.real \
 && printf '%s\n' '#!/bin/sh' \
      'case " $* " in *" --boot "*|*" --single "*|*" -V "*|*" --version "*|*" -C "*) exec /usr/lib/postgresql/17/bin/postgres.real "$@";; esac' \
      'LD_PRELOAD=/usr/lib/x86_64-linux-gnu/faketime/libfaketime.so.1 FAKETIME_TIMESTAMP_FILE=/tmp/faketime FAKETIME_CACHE_DURATION=1 FAKETIME_DONT_FAKE_MONOTONIC=1 exec /usr/lib/postgresql/17/bin/postgres.real "$@"' \
      > /usr/lib/postgresql/17/bin/postgres \
 && chmod 755 /usr/lib/postgresql/17/bin/postgres
