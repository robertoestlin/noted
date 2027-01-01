#!/usr/bin/env bash
set -euo pipefail

PROJECT="Noted.csproj"
RID="win-x64"
CONFIG="Release"
OUTDIR="dist/${RID}"
BASE_EXE="Noted.exe"

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "${ROOT}"

# The published exe carries the version in its file name. Only the file is renamed: the assembly
# itself must stay "Noted", since WPF resource URIs depend on the assembly name.
VERSION="$(grep -m1 '<Version>' "${PROJECT}" | sed 's/.*<Version>\([^<]*\)<\/Version>.*/\1/' | tr -d '\r')"
if [ -z "${VERSION}" ]; then
  echo "error: could not read <Version> from ${PROJECT}" >&2
  exit 1
fi
# Checked before anything in dist is touched, so a refused build leaves the stable exe in place.
if ! [[ "${VERSION}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "error: ${VERSION} is not a stable version. Only x.y.z is published to dist, never alpha builds." >&2
  exit 1
fi
VERSIONED_EXE="Noted-${VERSION}.exe"

# WSL: its own dotnet is a Linux SDK, which can't build a WPF app.
# Use the Windows SDK. Git Bash on Windows doesn't need this.
DOTNET="dotnet"
if command -v wslpath >/dev/null 2>&1; then
  if command -v dotnet.exe >/dev/null 2>&1; then
    DOTNET="dotnet.exe"
  else
    DOTNET="/mnt/c/Program Files/dotnet/dotnet.exe"
  fi
fi

echo "Publishing ${PROJECT} to ${OUTDIR} ..."

mkdir -p "${OUTDIR}"
echo "Removing previous Noted binaries from ${OUTDIR} ..."
rm -f "${OUTDIR}/${BASE_EXE}" "${OUTDIR}"/Noted-*.exe

"${DOTNET}" publish "${PROJECT}" \
  -c "${CONFIG}" \
  -r "${RID}" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishReadyToRun=false \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:IncludeAllContentForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  -o "${OUTDIR}"

mv -f "${OUTDIR}/${BASE_EXE}" "${OUTDIR}/${VERSIONED_EXE}"

echo
echo "Done. Folder output:"
echo "  ${OUTDIR}"
echo
echo "Main executable:"
echo "  ${OUTDIR}/${VERSIONED_EXE}"
