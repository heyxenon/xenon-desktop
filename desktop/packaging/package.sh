#!/bin/sh
# Builds xenon-linux-<arch>.deb, for this computer's architecture or ARCH=amd64|arm64:
# VERSION=0.2.0 ARCH=arm64 packaging/package.sh
set -e
cd "$(dirname "$0")/.."
export VERSION="${VERSION:-$(sed -n 's/.*"\."[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' ../.release-please-manifest.json)}" ARCH="${ARCH:-$(dpkg --print-architecture)}"
case $ARCH in
amd64) rid=linux-x64 machine=x86_64 ;;
arm64) rid=linux-arm64 machine=arm64 ;;
*) echo "no .deb for $ARCH" >&2; exit 2 ;;
esac
GOARCH=$ARCH ../core/libxenon/build.sh desktop
rm -rf publish
dotnet publish -c Release -r "$rid" --self-contained -p:Version="$VERSION" -p:Build=$(( $(git log -1 --format=%ct) / 60 )) -o publish
# Debian's copyright file: xenon's licence in full, and where the third-party notices are.
mkdir -p obj
{
	cat <<-EOF
	Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
	Upstream-Name: xenon
	Upstream-Contact: contact.us@heyxenon.com
	Source: https://github.com/heyxenon/xenon-desktop

	Files: *
	Copyright: 2026 Gokul Adethya and Indresh P
	License: AGPL-3.0
	Comment: The third-party notices are in /usr/share/doc/xenon/NOTICES.

	License: AGPL-3.0
	EOF
	sed 's/^$/./; s/^/ /' publish/LICENSE.txt
} > obj/copyright
go run github.com/goreleaser/nfpm/v2/cmd/nfpm@v2.49.0 package -f packaging/nfpm.yaml -p deb -t "xenon-linux-$machine.deb"
