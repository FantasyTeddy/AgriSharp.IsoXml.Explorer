#!/usr/bin/env sh
# Copies a release of the Inter font into the app, in src/AgriSharp.IsoXml.Explorer/wwwroot/lib/inter: the variable
# font (all weights in one file), Latin letters only, as fontsource packages it, with its licence. Not part of the build:
# run it by hand to update, then update the version in THIRD-PARTY-NOTICES.md and look at the page. Needs Node.js (npm).
#
# Usage: tools/update-inter.sh 5.3.2
set -eu
cd "$(dirname "$0")/.."

version="${1:?Give the version of @fontsource-variable/inter to copy, e.g. 5.3.2}"
target="src/AgriSharp.IsoXml.Explorer/wwwroot/lib/inter"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

(
    cd "$work"
    npm init --yes > /dev/null
    npm install --omit=dev --ignore-scripts --no-audit --no-fund "@fontsource-variable/inter@$version" > /dev/null
)
package="$work/node_modules/@fontsource-variable/inter"
installed="$(node -p "require(process.argv[1]).version" "$package/package.json")"
if [ "$installed" != "$version" ]; then
    echo "npm installed @fontsource-variable/inter $installed, not $version" >&2
    exit 1
fi

# Copy into the work folder first, so that a release laid out differently fails before the old files are removed.
mkdir "$work/out"
cp "$package/files/inter-latin-wght-normal.woff2" "$package/LICENSE" "$work/out/"
rm -rf "$target"
mkdir -p "$(dirname "$target")"
cp -R "$work/out" "$target"

ls -l "$target"
