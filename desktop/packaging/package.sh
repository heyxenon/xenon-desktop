#!/bin/sh
# Builds the .deb for this computer's architecture:
# VERSION=0.2.0 BUILD=7 packaging/package.sh
set -e
cd "$(dirname "$0")/.."
export VERSION="${VERSION:-0.1.0}" ARCH="$(dpkg --print-architecture)"
case $ARCH in
amd64) rid=linux-x64 ;;
arm64) rid=linux-arm64 ;;
*) echo "no .deb for $ARCH" >&2; exit 2 ;;
esac
../shared/libxenon/build.sh desktop
rm -rf publish
dotnet publish -c Release -r "$rid" --self-contained -p:Version="$VERSION" -p:Build="${BUILD:-1}" -o publish
go run github.com/goreleaser/nfpm/v2/cmd/nfpm@v2.49.0 package -f packaging/nfpm.yaml -p deb -t "xenon_${VERSION}_${ARCH}.deb"
