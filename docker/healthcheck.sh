#!/bin/sh
# Port and URL base can be changed in the app, so read them from its config.
port=8787
base=""

if [ -f /config/config.xml ]; then
    p=$(sed -n 's:.*<Port>\([0-9]*\)</Port>.*:\1:p' /config/config.xml | head -n 1)
    b=$(sed -n 's:.*<UrlBase>\(.*\)</UrlBase>.*:\1:p' /config/config.xml | head -n 1)
    [ -n "$p" ] && port="$p"
    b="${b#/}"
    b="${b%/}"
    [ -n "$b" ] && base="/$b"
fi

exec curl -fsS -o /dev/null "http://127.0.0.1:${port}${base}/ping"
