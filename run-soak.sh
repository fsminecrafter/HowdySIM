#!/bin/sh
# Builds the headless test once, then runs it. usage: run-soak.sh [days] [seed] [map.png] [log|quiet|biz|folk|starve] [kill=Gunsmith@4]
cd "$(dirname "$0")"; [ -n "$NOBUILD" ] || dotnet build src/HowdySim.Soak -c Release -v q 2>&1 | grep -E "error" | sort -u | cut -c1-260
exec dotnet src/HowdySim.Soak/bin/Release/net10.0/HowdySim.Soak.dll "$@"
