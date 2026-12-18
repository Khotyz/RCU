#!/bin/sh
set -e
if [ "$(id -u)" -ne 0 ]; then
  exec sudo "$0" "$@"
fi
systemctl disable --now rcu-helper.service 2>/dev/null || true
rm -f /etc/systemd/system/rcu-helper.service
systemctl daemon-reload
rm -rf /opt/red-control-utility
echo "RCU service removed. Settings in /etc/rcu and /var/lib/rcu were kept."
