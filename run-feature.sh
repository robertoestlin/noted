#!/usr/bin/env bash
# Builds the current feature branch and runs it as Noted-<branch>.exe with its own test notes,
# beside the user's own Noted.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "${ROOT}"

BRANCH="$(git branch --show-current)"
if [ -z "${BRANCH}" ] || [ "${BRANCH}" = "main" ]; then
  echo "error: run this from a feature branch, not from ${BRANCH:-a detached HEAD}" >&2
  exit 1
fi

NAME="${BRANCH//\//-}"
EXE="Noted-${NAME}.exe"
OUTDIR="${ROOT}/bin/Debug/net10.0-windows"
DATA="C:\\tools\\backup\\noted-test\\${NAME}"

# /init starts Windows programs even when WSL can't run an .exe directly.
SYS="/mnt/c/Windows/System32"
is_running() {
  /init "${SYS}/tasklist.exe" tasklist /FO CSV /NH /FI "IMAGENAME eq ${EXE}" </dev/null | grep -qiF "\"${EXE}\""
}

if is_running; then
  echo "Closing the earlier ${EXE} ..."
  # Without /F, so it saves its notes first.
  /init "${SYS}/taskkill.exe" taskkill /IM "${EXE}" </dev/null >/dev/null || true
  for _ in {1..15}; do
    is_running || break
    sleep 1
  done
  if is_running; then
    echo "error: ${EXE} is still open. Close it and try again." >&2
    exit 1
  fi
fi

echo "Building ${BRANCH} ..."
/init "/mnt/c/Program Files/dotnet/dotnet.exe" dotnet build Noted.csproj -c Debug -nologo -v quiet -clp:ErrorsOnly </dev/null

# Only the file is renamed: the assembly must stay "Noted", since WPF resource URIs depend on it.
cp -f "${OUTDIR}/Noted.exe" "${OUTDIR}/${EXE}"

cd "${OUTDIR}"
setsid nohup /init "${OUTDIR}/${EXE}" "${EXE}" --data "${DATA}" </dev/null >/dev/null 2>&1 &

sleep 5
if ! is_running; then
  echo "error: ${EXE} did not start" >&2
  exit 1
fi

echo "Running: ${EXE}"
echo "Window:  Noted TEST - ${DATA}"
echo "Notes:   ${DATA}"
