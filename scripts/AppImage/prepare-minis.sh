#!/usr/bin/env bash
# The headless build editor has no ALSA sequencer. Embed the locked package
# for this checkout only, leaving the player's runtime startup attribute intact.
set -euo pipefail
package=Packages/jp.keijiro.minis
revision=$(jq -er '.dependencies["jp.keijiro.minis"].hash' Packages/packages-lock.json)
[[ "$revision" =~ ^[0-9a-f]{40}$ ]]
tmp=$(mktemp -d)
git init --quiet --bare "$tmp"
git -C "$tmp" fetch --depth=1 https://github.com/polson/Minis.git "$revision"
mkdir "$package"
git -C "$tmp" archive "$revision" "$package" | tar -x
init=$package/Backend/Initialization.cs
grep -Fq '[UnityEditor.InitializeOnLoadMethod]' "$init"
sed -i '/^ *\[UnityEditor\.InitializeOnLoadMethod\]$/d' "$init"
if grep -Fq 'UnityEditor.InitializeOnLoadMethod' "$init"; then exit 1; fi
grep -Fq '[UnityEngine.RuntimeInitializeOnLoadMethod(' "$init"
