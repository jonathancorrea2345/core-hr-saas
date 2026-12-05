#!/bin/sh
# Creates a self-signed certificate for local development, shared by the API and the web.
set -eu

cd /certs

# Valid while it lasts at least one more day and the key belongs to the certificate.
is_valid() {
    [ -f corehr.crt ] && [ -f corehr.key ] \
        && openssl x509 -in corehr.crt -noout -checkend 86400 >/dev/null 2>&1 \
        && [ "$(openssl x509 -in corehr.crt -noout -pubkey)" = "$(openssl pkey -in corehr.key -pubout 2>/dev/null)" ]
}

if ! is_valid; then
    # Written aside first, so an interrupted run never leaves a half-written file in place.
    openssl req -x509 -newkey rsa:2048 -nodes -days 365 \
        -keyout corehr.key.tmp -out corehr.crt.tmp -subj "/CN=localhost" \
        -addext "subjectAltName=DNS:localhost,DNS:api,DNS:web,IP:127.0.0.1" \
        -addext "extendedKeyUsage=serverAuth"
    mv corehr.key.tmp corehr.key
    mv corehr.crt.tmp corehr.crt
fi

# Applied on every run. The .NET images run as the unprivileged user 1654.
chown 1654:1654 corehr.key corehr.crt
chmod 600 corehr.key
chmod 644 corehr.crt
