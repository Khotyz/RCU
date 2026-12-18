#!/bin/sh
set -e
if [ "$(id -u)" -ne 0 ]; then
  exec sudo "$0" "$@"
fi
here="$(cd "$(dirname "$0")" && pwd)"
target=/opt/red-control-utility
mkdir -p "$target"
if [ -f "$here/rcu-helper" ]; then
  cp -a "$here"/. "$target"/
fi
if [ ! -x "$target/rcu-helper" ]; then
  echo "rcu-helper not found" >&2
  exit 1
fi
mkdir -p /etc/rcu
[ -f /etc/rcu/helper.conf ] || cp "$here/helper.conf" /etc/rcu/helper.conf
getent group rcu >/dev/null || groupadd --system rcu
user="${SUDO_USER:-}"
if [ -n "$user" ] && [ "$user" != root ]; then
  usermod -aG rcu "$user"
  echo "Added $user to the rcu group. Sign out and back in for it to apply."
fi
cp "$here/rcu-helper.service" /etc/systemd/system/rcu-helper.service
systemctl daemon-reload
systemctl enable --now rcu-helper.service
echo "RCU service installed and started."
