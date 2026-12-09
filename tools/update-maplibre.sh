#!/usr/bin/env sh
# Copies a release of MapLibre GL JS into the app, in src/AgriSharp.IsoXml.Explorer/wwwroot/lib/maplibre-gl, with the
# licence texts of the packages it bundles. Not part of the build: run it by hand to update, then update the version in
# THIRD-PARTY-NOTICES.md and check the map. Needs Node.js (npm).
#
# Usage: tools/update-maplibre.sh 6.21.0
set -eu
cd "$(dirname "$0")/.."

version="${1:?Give the version to copy, e.g. 6.21.0}"
target="src/AgriSharp.IsoXml.Explorer/wwwroot/lib/maplibre-gl"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Reads a field of a package.json; the path is passed as an argument, so that Git Bash on Windows converts it.
field() {
    node -p "require(process.argv[1]).$2 || ''" "$1"
}

(
    cd "$work"
    npm init --yes > /dev/null
    npm install --omit=dev --ignore-scripts --no-audit --no-fund "maplibre-gl@$version" > /dev/null
)
package="$work/node_modules/maplibre-gl"
installed="$(field "$package/package.json" version)"
if [ "$installed" != "$version" ]; then
    echo "npm installed maplibre-gl $installed, not $version" >&2
    exit 1
fi

rm -rf "$target"
mkdir -p "$target"
cp "$package/dist/maplibre-gl.mjs" "$package/dist/maplibre-gl-worker.mjs" "$package/dist/maplibre-gl.css" \
    "$package/LICENSE.txt" "$target/"

# The packages bundled into the files above are MapLibre's dependencies. npm installs the newest versions its
# package.json allows, which can be newer than the ones bundled; their licences are the same.
{
    echo "MapLibre GL JS $version bundles code of the following packages. Their licence texts follow, as npm installed"
    echo "the packages with maplibre-gl $version."
    # Every installed package, also a second version npm nests inside another package's node_modules.
    find "$work/node_modules" -name package.json | grep -E '/node_modules/(@[^/]+/)?[^/]+/package\.json$' | sort |
    while read -r manifest; do
        dir="${manifest%package.json}"
        name="${dir%/}"
        name="${name##*/node_modules/}"
        case "$name" in
            maplibre-gl | @types/*) continue ;; # MapLibre itself; type declarations are not bundled
        esac
        echo
        echo "--------------------------------------------------------------------------------"
        echo "$name $(field "$dir/package.json" version) ($(field "$dir/package.json" license))"
        echo
        found=""
        for file in "$dir"LICENSE* "$dir"LICENCE* "$dir"license* "$dir"License*; do
            if [ -f "$file" ]; then
                cat "$file"
                found=yes
                break
            fi
        done
        [ -n "$found" ] || echo "(The package has no licence file.)"
    done
} > "$target/THIRD-PARTY-LICENSES.txt"

ls -l "$target"
