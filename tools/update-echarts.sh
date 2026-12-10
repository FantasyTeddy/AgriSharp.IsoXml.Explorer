#!/usr/bin/env sh
# Copies a release of Apache ECharts into the app, in src/AgriSharp.IsoXml.Explorer/wwwroot/lib/echarts: its common
# build (line charts, tooltip, axis pointer, data zoom and more; a classic script that sets window.echarts), with its
# licence and notice and the licence texts of the packages it bundles. Not part of the build: run it by hand to update,
# then update the version in THIRD-PARTY-NOTICES.md and check the charts. Needs Node.js (npm).
#
# Usage: tools/update-echarts.sh 6.1.0
set -eu
cd "$(dirname "$0")/.."

version="${1:?Give the version to copy, e.g. 6.1.0}"
target="src/AgriSharp.IsoXml.Explorer/wwwroot/lib/echarts"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Reads a field of a package.json; the path is passed as an argument, so that Git Bash on Windows converts it.
field() {
    node -p "require(process.argv[1]).$2 || ''" "$1"
}

(
    cd "$work"
    npm init --yes > /dev/null
    npm install --omit=dev --ignore-scripts --no-audit --no-fund "echarts@$version" > /dev/null
)
package="$work/node_modules/echarts"
installed="$(field "$package/package.json" version)"
if [ "$installed" != "$version" ]; then
    echo "npm installed echarts $installed, not $version" >&2
    exit 1
fi

rm -rf "$target"
mkdir -p "$target"
# The LICENSE names further files under licenses/ (e.g. code of d3 that ECharts embeds).
cp "$package/dist/echarts.common.min.js" "$package/LICENSE" "$package/NOTICE" "$target/"
cp -r "$package/licenses" "$target/"

# The packages bundled into the file above are ECharts' dependencies, which it pins to exact versions.
{
    echo "Apache ECharts $version bundles code of the following packages. Their licence texts follow, as npm installed"
    echo "the packages with echarts $version."
    find "$work/node_modules" -name package.json | grep -E '/node_modules/(@[^/]+/)?[^/]+/package\.json$' | sort |
    while read -r manifest; do
        dir="${manifest%package.json}"
        name="${dir%/}"
        name="${name##*/node_modules/}"
        case "$name" in
            echarts) continue ;;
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
