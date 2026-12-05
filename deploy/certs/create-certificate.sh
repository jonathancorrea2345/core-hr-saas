#!/bin/sh
# Creates a self-signed certificate for local development, shared by the API and the web.
set -eu

cd /certs

# Keep the current certificate while it is valid for at least one more day.
if [ -f corehr.key ] && openssl x509 -in corehr.crt -noout -checkend 86400 >/dev/null 2>&1; then
    exit 0
fi

openssl req -x509 -newkey rsa:2048 -nodes -days 365 \
    -keyout corehr.key -out corehr.crt -subj "/CN=localhost" \
    -addext "subjectAltName=DNS:localhost,DNS:api,DNS:web,IP:127.0.0.1" \
    -addext "extendedKeyUsage=serverAuth"

# The .NET images run as the unprivileged user 1654.
chown 1654:1654 corehr.key corehr.crt
chmod 600 corehr.key
chmod 644 corehr.crt
