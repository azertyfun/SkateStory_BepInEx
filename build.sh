#!/bin/bash

set -ueo pipefail

BEPINEX_VER=5.4.23.5
BEPINEX_FILE="BepInEx_win_x64_$BEPINEX_VER.zip"
BEPINEX_URL="https://github.com/BepInEx/BepInEx/releases/download/v$BEPINEX_VER/$BEPINEX_FILE"
BEPINEX_MD5=a3d16018b163e250a7e6ac470c5c6347

SKATE_STORY="$1"
test -d "$SKATE_STORY"
UNITY="$2"
test -d "$UNITY"

get_unstripped_assemblies() {
    rm -rf "$1"
    mkdir "$1"

    # Frankly it's quite possible I am including too much.
    # Someone more motivated than me can start removing DLLs and running the game
    # again and again until they are satisfied.

    find "$SKATE_STORY"/SkateStory_Data/Managed \( -name "System*.dll" -or -name "Mono*.dll" \) -printf "%f\n" | while read dll; do
        dll1="$UNITY"/Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32/"$dll"
        dll2="$UNITY"/Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32/Facades/"$dll"
        if [[ -f $dll1 ]]; then
            cp "$dll1" "$1"/
        else
            cp "$dll2" "$1"/
        fi
    done

    # On top of the unstripped versions of the DLLs from the game, we apparently need the following ones
    cp "$UNITY"/Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32/{mscorlib,Microsoft.CSharp,Facades/netstandard}.dll "$1"/
    cp "$UNITY"/Editor/Data/PlaybackEngines/windowsstandalonesupport/Variations/mono/Managed/*.* "$1"/
}

check_bepinex_md5() {
    if [[ "$(md5sum "$BEPINEX_FILE" | cut -d" " -f1)" = "$BEPINEX_MD5" ]]; then
        return 0
    else
        return 1
    fi
}

if ! [[ -f $BEPINEX_FILE ]] || ! check_bepinex_md5; then
    echo "Downloading $BEPINEX_URL -> $BEPINEX_FILE"
    curl -L -o "$BEPINEX_FILE" -f "$BEPINEX_URL"
fi
check_bepinex_md5

rm -rf out
mkdir -p out/BepInEx/{plugins,patchers}

echo "[*] Extracting BepInEx $BEPINEX_VER"
unzip -d out "$BEPINEX_FILE"

echo "[*] Configuring doorstop to use unstripped_corlib"
sed -i \
    's/dll_search_path_override =/dll_search_path_override = unstripped_corlib/' \
    out/doorstop_config.ini

echo "[*] Acquiring unstriped assemblies"
get_unstripped_assemblies out/unstripped_corlib

echo "[*] Building preload patches"
pushd SkateStory_BepInEx.Preload >/dev/null
    dotnet build
popd >/dev/null
cp ./SkateStory_BepInEx.Preload/bin/Debug/net46/SkateStory_BepInEx.Preload.dll out/BepInEx/patchers

echo "[*] Building runtime mod"
pushd SkateStory_BepInEx.Runtime >/dev/null
    dotnet build
popd >/dev/null
cp ./SkateStory_BepInEx.Runtime/bin/Debug/netstandard2.1/SkateStory_BepInEx.Runtime.dll out/BepInEx/plugins

pushd out
    zip -r ../SkateStory-BepInEx-$(git describe --tags --always).zip *
popd
