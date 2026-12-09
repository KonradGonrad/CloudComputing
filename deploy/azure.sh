#!/usr/bin/env bash
# Run only after agreeing on region, budget and resource-group ownership.
set -euo pipefail
: "${AZURE_GROUP:?Set a dedicated resource group}" "${AZURE_REGION:?Set the region}" "${CLOUDBOX_PREFIX:?Set a unique lowercase alphanumeric prefix}"
: "${SQL_PASSWORD:?Set a strong SQL administrator password}" "${PILOT_ANTONI:?Set pilot password}" "${PILOT_FABIAN:?Set pilot password}"
[[ "$CLOUDBOX_PREFIX" =~ ^[a-z][a-z0-9]{4,16}$ ]] || exit 2
cd "$(dirname "$0")/.."
group=$AZURE_GROUP
prefix=$CLOUDBOX_PREFIX
storage="${prefix}files"
site="${prefix}-web"
server="${prefix}-sql"
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
az account show --query '{subscription:name,id:id}' -o table
dotnet publish CloudBox -c Release -o "$dir/site"
(cd "$dir/site" && zip -qr "$dir/site.zip" .)
az group create -n "$group" -l "$AZURE_REGION" -o none
az storage account create -g "$group" -n "$storage" -l "$AZURE_REGION" --sku Standard_LRS --kind StorageV2 --allow-blob-public-access false --https-only true --min-tls-version TLS1_2 -o none
az storage account blob-service-properties update -g "$group" -n "$storage" --enable-versioning true -o none
export AZURE_STORAGE_CONNECTION_STRING
AZURE_STORAGE_CONNECTION_STRING=$(az storage account show-connection-string -g "$group" -n "$storage" --query connectionString -o tsv)
az storage container create --name documents --public-access off -o none
az sql server create -g "$group" -n "$server" -l "$AZURE_REGION" -u cbadmin -p "$SQL_PASSWORD" -o none
az sql db create -g "$group" -s "$server" -n cloudbox --service-objective Basic -o none
az appservice plan create -g "$group" -n "$prefix-plan" --sku B1 --is-linux -o none
az webapp create -g "$group" -p "$prefix-plan" -n "$site" --runtime 'DOTNETCORE:10.0' -o none
az webapp update -g "$group" -n "$site" --https-only true -o none
addresses=$(az webapp show -g "$group" -n "$site" --query outboundIpAddresses -o tsv)
IFS=',' read -ra ips <<< "$addresses"
for ip in "${ips[@]}"; do
  az sql server firewall-rule create -g "$group" -s "$server" -n "web-${ip//./-}" --start-ip-address "$ip" --end-ip-address "$ip" -o none
done
# Quote the password as an ADO.NET connection-string value.
escaped=${SQL_PASSWORD//\"/\"\"}
sql="Server=tcp:$server.database.windows.net,1433;Database=cloudbox;User ID=cbadmin;Password=\"$escaped\";Encrypt=True;TrustServerCertificate=False"
az webapp config appsettings set -g "$group" -n "$site" --settings "ConnectionStrings__Sql=$sql" "ConnectionStrings__Storage=$AZURE_STORAGE_CONNECTION_STRING" "Pilot__antoni=$PILOT_ANTONI" "Pilot__fabian=$PILOT_FABIAN" -o none
az webapp deploy -g "$group" -n "$site" --src-path "$dir/site.zip" --type zip -o none
echo "https://$site.azurewebsites.net"
