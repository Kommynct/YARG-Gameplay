#!/usr/bin/env bash
# Stage a pinned embedded package only in the disposable Linux build checkout.
set -euo pipefail
scripts=scripts/AppImage
package=Packages/com.thenathannator.hidrogen
archive=work/hidrogen-source.tar.gz
read -r version url hash < <(jq -r '."hidrogen-source" | [.version, .url, .sha256] | @tsv' "$scripts/tools.lock.json")
test "$(jq -r '.dependencies["com.thenathannator.hidrogen"].version' Packages/packages-lock.json)" = "$version"
mkdir -p work
curl --fail --location --retry 3 --output "$archive" "$url"
echo "$hash  $archive" | sha256sum --check -
mkdir "$package"
tar -xzf "$archive" --strip-components=1 -C "$package"
patch -d "$package" -p1 --fuzz=0 < "$scripts/hidrogen-discovery.patch"
cp "$scripts/LinuxHidDiscovery.cs" "$package/HIDrogen/Backends/HID/"
# Unity needs a stable asset ID for the extra source in the embedded package.
printf 'fileFormatVersion: 2\nguid: 0279ae18aab848e992e67021abbb1764\n' > "$package/HIDrogen/Backends/HID/LinuxHidDiscovery.cs.meta"
