#!/bin/sh
# Builds the game and prints only the errors.
dotnet build src/HowdySim.Game -c Release -v q 2>&1 | grep -E "error" | sed 's/ \[.*//; s/.*HowdySim\.\([A-Za-z]*\)[\\/]/\1: /' | sort -u | cut -c1-300 | head -${1:-30}
