# Build

Targets `net9.0-windows`. WSL's `dotnet` is 8.x and won't build it — use the Windows SDK:

```
'/mnt/c/Program Files/dotnet/dotnet.exe' build Noted.csproj -c Debug
```

# Run

Build first, then launch the exe detached from WSL:

```
cd /mnt/c/git/Noted/bin/Debug/net9.0-windows
setsid nohup /init "$PWD/Noted.exe" Noted.exe >/dev/null 2>&1 &
```

Check that it is running:

```
/init /mnt/c/Windows/System32/tasklist.exe tasklist /FI "IMAGENAME eq Noted.exe"
```

Close Noted before rebuilding; Windows locks the output files while it runs.

# Launching Windows programs from WSL

`/init <path to exe> <program name> [args]` works even when running an `.exe` directly fails with "Exec format error" (WSL interop not registered). The program name is required, otherwise the first argument is swallowed. The build command then becomes:

```
/init '/mnt/c/Program Files/dotnet/dotnet.exe' dotnet build Noted.csproj -c Debug
```
