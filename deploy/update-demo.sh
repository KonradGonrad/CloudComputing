#!/usr/bin/env bash
# Update only an already-configured CloudBox demo. Does not provision resources.
set -euo pipefail
umask 077
cd "$(dirname "$0")/.."
: "${AZURE_GROUP:?Set AZURE_GROUP}" "${AZURE_SITE:?Set AZURE_SITE}"
mode=$(az webapp config appsettings list -g "$AZURE_GROUP" -n "$AZURE_SITE" --query "[?name=='CloudBoxMode'].value | [0]" -o tsv)
[[ "$mode" == AppServiceDisk ]] || { echo "Expected AppServiceDisk demo" >&2; exit 1; }
host=$(az webapp show -g "$AZURE_GROUP" -n "$AZURE_SITE" --query defaultHostName -o tsv)
[[ "$host" == *.azurewebsites.net ]] || exit 1
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
dotnet publish CloudBox -c Release -p:UseAppHost=false -o "$stage/site"
if find "$stage/site" \( -name App_Data -o -name '*.password' -o -name '*.pem' -o -name '*.pfx' -o -name '*.db' -o -name '.env*' \) | grep .; then
  echo 'Unexpected private files in publish directory.' >&2
  exit 1
fi
gitleaks dir --redact --no-banner "$stage/site"
(cd "$stage/site" && zip -qr "$stage/site.zip" *.dll *.json wwwroot runtimes/unix runtimes/linux-x64/native/libe_sqlite3.so)
az webapp deploy -g "$AZURE_GROUP" -n "$AZURE_SITE" --src-path "$stage/site.zip" --type zip --timeout 300000 --only-show-errors -o none
curl --retry 5 --retry-delay 4 -fsS "https://$host/health"
