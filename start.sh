#!/usr/bin/env sh
set -eu
cd "$(dirname "$0")"
echo "Starting Rally at http://localhost:5180/ . Press Ctrl+C to stop."
exec dotnet run --project src/Rally --launch-profile Rally
