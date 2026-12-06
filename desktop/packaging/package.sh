#!/bin/sh
# Builds xenon-linux-<arch>.deb, for this computer's architecture or ARCH=amd64|arm64:
# VERSION=0.2.0 ARCH=arm64 packaging/package.sh
# The build number is the release commit's time in minutes, which only grows.
set -e
cd "$(dirname "$0")/.."
export VERSION="${VERSION:-0.1.0}" ARCH="${ARCH:-$(dpkg --print-architecture)}"
case $ARCH in
amd64) rid=linux-x64 machine=x86_64 ;;
arm64) rid=linux-arm64 machine=arm64 ;;
*) echo "no .deb for $ARCH" >&2; exit 2 ;;
esac
GOARCH=$ARCH ../shared/libxenon/build.sh desktop
rm -rf publish
dotnet publish -c Release -r "$rid" --self-contained -p:Version="$VERSION" -p:Build=$(( $(git log -1 --format=%ct) / 60 )) -o publish
go run github.com/goreleaser/nfpm/v2/cmd/nfpm@v2.49.0 package -f packaging/nfpm.yaml -p deb -t "xenon-linux-$machine.deb"
