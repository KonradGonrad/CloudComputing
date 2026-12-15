#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../CloudBox"
export CloudBoxMode=Local
export DataDirectory="${DataDirectory:-$PWD/App_Data}"
mkdir -p "$DataDirectory"
umask 077
if [[ ! -f "$DataDirectory/localhost.pfx" ]]; then
  openssl req -x509 -newkey rsa:2048 -nodes -days 90 -subj '/CN=localhost' -addext 'subjectAltName=DNS:localhost,IP:127.0.0.1' -keyout "$DataDirectory/key.pem" -out "$DataDirectory/cert.pem" 2>/dev/null
  openssl pkcs12 -export -out "$DataDirectory/localhost.pfx" -inkey "$DataDirectory/key.pem" -in "$DataDirectory/cert.pem" -passout pass:
fi
export Admin=admin
export PublicUrl="${PublicUrl:-https://localhost:${PORT:-7443}}"
if [[ -z "${CONTAINER:-}" && -z "${Smtp__Host:-}" ]] && ! curl -fsS http://127.0.0.1:8025/api/v1/info >/dev/null 2>&1; then
  if command -v mailpit >/dev/null; then
    mailpit --smtp 127.0.0.1:1025 --listen 127.0.0.1:8025 &
  else
    docker compose -f ../compose.yaml up -d mailpit
  fi
fi
for user in antoni fabian admin; do
  file="$DataDirectory/$user.password"
  [[ -f "$file" ]] || { openssl rand -hex 18 | tr -d '\n' > "$file"; echo 'aA1!' >> "$file"; }
  export "Pilot__$user=$(cat "$file")"
done
export ASPNETCORE_Kestrel__Certificates__Default__Path="$DataDirectory/localhost.pfx"
if [[ -n "${CONTAINER:-}" ]]; then
  exec dotnet CloudBox.dll --urls https://+:7443
fi
exec dotnet run --no-launch-profile --urls "https://localhost:${PORT:-7443}" "$@"
