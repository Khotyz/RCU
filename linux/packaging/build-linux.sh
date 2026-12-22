#!/bin/bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
version="${1:?version required}"
out="$root/dist"
work="$root/linux/build"
rm -rf "$work"
mkdir -p "$work/app" "$out"

dotnet publish "$root/linux/RcuLinux.App/RcuLinux.App.csproj" -c Release -r linux-x64 --self-contained true -p:Version="$version" -p:DebugType=None -p:DebugSymbols=false -o "$work/app"
dotnet publish "$root/linux/RcuLinux.Helper/RcuLinux.Helper.csproj" -c Release -r linux-x64 --self-contained true -p:Version="$version" -p:DebugType=None -p:DebugSymbols=false -o "$work/app"

cp "$root/RedControlUtility/Assets/AppIcon.png" "$work/app/red-control-utility.png"
chmod +x "$work/app/rcu" "$work/app/rcu-helper"

pkg="$work/pkg"
mkdir -p "$pkg"
cp -a "$work/app" "$pkg/red-control-utility"
cp "$root/linux/packaging/install-helper.sh" "$root/linux/packaging/uninstall-helper.sh" "$root/linux/packaging/rcu-helper.service" "$root/linux/packaging/helper.conf" "$root/linux/packaging/red-control-utility.desktop" "$pkg/red-control-utility/"
tar -C "$pkg" -czf "$out/RCU-Linux-Portable-$version.tar.gz" red-control-utility

helper="$work/helper"
mkdir -p "$helper/red-control-utility-helper"
cp -a "$work/app"/. "$helper/red-control-utility-helper/"
rm -f "$helper/red-control-utility-helper/rcu" "$helper/red-control-utility-helper/red-control-utility.png"
cp "$root/linux/packaging/install-helper.sh" "$root/linux/packaging/uninstall-helper.sh" "$root/linux/packaging/rcu-helper.service" "$root/linux/packaging/helper.conf" "$helper/red-control-utility-helper/"
tar -C "$helper" -czf "$out/RCU-Linux-Helper-$version.tar.gz" red-control-utility-helper

deb="$work/deb"
mkdir -p "$deb/DEBIAN" "$deb/opt" "$deb/usr/bin" "$deb/usr/share/applications" "$deb/usr/share/icons/hicolor/256x256/apps" "$deb/lib/systemd/system" "$deb/etc/rcu"
cp -a "$work/app" "$deb/opt/red-control-utility"
ln -s /opt/red-control-utility/rcu "$deb/usr/bin/rcu"
cp "$root/linux/packaging/red-control-utility.desktop" "$deb/usr/share/applications/"
cp "$root/RedControlUtility/Assets/AppIcon.png" "$deb/usr/share/icons/hicolor/256x256/apps/red-control-utility.png"
cp "$root/linux/packaging/rcu-helper.service" "$deb/lib/systemd/system/"
cp "$root/linux/packaging/helper.conf" "$deb/etc/rcu/helper.conf"
echo "/etc/rcu/helper.conf" > "$deb/DEBIAN/conffiles"
cp "$root/linux/packaging/deb/postinst" "$root/linux/packaging/deb/prerm" "$root/linux/packaging/deb/postrm" "$deb/DEBIAN/"
chmod 0755 "$deb/DEBIAN/postinst" "$deb/DEBIAN/prerm" "$deb/DEBIAN/postrm"
size=$(du -sk "$deb" | cut -f1)
cat > "$deb/DEBIAN/control" <<CONTROL
Package: red-control-utility
Version: $version
Section: utils
Priority: optional
Architecture: amd64
Installed-Size: $size
Depends: libc6, libstdc++6, zlib1g, libfontconfig1, libx11-6, libice6, libsm6
Recommends: systemd
Maintainer: Khotyz <noreply@users.noreply.github.com>
Homepage: https://github.com/Khotyz/RCU
Description: Lightweight GPU monitoring and tuning for AMD Radeon
 Clocks, undervolt, power limit, fan curve and per-game profiles through
 the amdgpu driver, with a small root service that applies the settings.
CONTROL
dpkg-deb --build --root-owner-group "$deb" "$out/RCU-Linux-$version-amd64.deb"

appdir="$work/RCU.AppDir"
mkdir -p "$appdir/usr/bin" "$appdir/usr/share/applications" "$appdir/usr/share/icons/hicolor/256x256/apps"
cp -a "$work/app"/. "$appdir/usr/bin/"
cp "$root/linux/packaging/red-control-utility.desktop" "$appdir/red-control-utility.desktop"
cp "$root/linux/packaging/red-control-utility.desktop" "$appdir/usr/share/applications/"
cp "$root/RedControlUtility/Assets/AppIcon.png" "$appdir/red-control-utility.png"
cp "$root/RedControlUtility/Assets/AppIcon.png" "$appdir/usr/share/icons/hicolor/256x256/apps/red-control-utility.png"
cat > "$appdir/AppRun" <<'APPRUN'
#!/bin/sh
here="$(dirname "$(readlink -f "$0")")"
exec "$here/usr/bin/rcu" "$@"
APPRUN
chmod +x "$appdir/AppRun"
tool="$work/appimagetool"
curl -fsSL -o "$tool" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
chmod +x "$tool"
ARCH=x86_64 "$tool" --appimage-extract-and-run "$appdir" "$out/RCU-Linux-$version-x86_64.AppImage"
