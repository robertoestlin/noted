#!/usr/bin/env bash
set -euo pipefail

# Copy General documentation package for repo/GitHub (maintainer machine: default Noted backup path).
# Source: canonical on-disk name (.docp = zip of package.json + pages + images).
GENERAL_DOC_SRC="c:/tools/backup/noted/doc-packages/noted-general.docp"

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

# WSL: its own dotnet is a Linux SDK, which can't build a WPF app, and it can't open c:/ paths.
# Use the Windows SDK and translate Windows paths. Git Bash on Windows needs neither.
DOTNET="dotnet"
if command -v wslpath >/dev/null 2>&1; then
  if command -v dotnet.exe >/dev/null 2>&1; then
    DOTNET="dotnet.exe"
  else
    DOTNET="/mnt/c/Program Files/dotnet/dotnet.exe"
  fi
  GENERAL_DOC_SRC="$(wslpath -u "${GENERAL_DOC_SRC}")"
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

DOC_PKG_DIR="${ROOT}/dist/doc-packages"
DOC_PKG_DEST="${DOC_PKG_DIR}/noted-general.docp"
mkdir -p "${DOC_PKG_DIR}"
if [ ! -f "${GENERAL_DOC_SRC}" ]; then
  echo "error: General doc package not found at ${GENERAL_DOC_SRC}" >&2
  exit 1
fi
# Remove the previous .json copy so the dist folder doesn't keep stale formats.
rm -f "${DOC_PKG_DIR}/noted-general.doc-package.json"
cp -f "${GENERAL_DOC_SRC}" "${DOC_PKG_DEST}"
echo
echo "Copied General doc package to:"
echo "  ${DOC_PKG_DEST}"
