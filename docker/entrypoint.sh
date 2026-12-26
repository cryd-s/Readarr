#!/bin/sh
set -e

PUID="${PUID:-99}"
PGID="${PGID:-100}"
umask "${UMASK:-022}"

if [ "$(id -u)" != "0" ]; then
    # Started with --user: run as that user and leave ownership alone.
    exec /app/bin/Readarr -nobrowser -data=/config
fi

mkdir -p /config

# Only the app's own folder is handed over, never the library.
if [ "$(stat -c '%u:%g' /config)" != "$PUID:$PGID" ]; then
    echo "Setting owner of /config to $PUID:$PGID"
    chown -R "$PUID:$PGID" /config
fi

exec gosu "$PUID:$PGID" /app/bin/Readarr -nobrowser -data=/config
