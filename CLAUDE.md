# Build

Targets `net10.0-windows`. WSL's own `dotnet` is 9.x and won't build it — use the Windows SDK:

```
'/mnt/c/Program Files/dotnet/dotnet.exe' build Noted.csproj -c Debug
```

# Run

Build first, then launch the exe detached from WSL:

```
cd /mnt/c/git/Noted/bin/Debug/net10.0-windows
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

# Reading the last screenshot

Pasting images with Ctrl+V often fails in the terminal. When the user mentions the last screenshot, find the newest one in the Windows screenshots folder and open it with the Read tool:

```
ls -t /mnt/c/Users/*/OneDrive/Pictures/Screenshots*/*.png | head -1
```

Use `head -2` or more when the user mentions several. The date and time are in the file name, so check that it is recent and say so if it looks old.

# Branches

- Always make changes on a feature branch, never directly on `main`. Give it a short name that says what it is about.
- Give each feature its own git worktree (`git worktree add --no-track ../Noted-<branch> -b <branch> origin/main`), beside the main folder and not inside it. Use `-` instead of `/` in branch names.
- Check for new commits on `main` both when starting a feature and every time you continue on one, meaning at each new prompt about an existing feature branch, before changing anything. Run `git fetch` and `git log HEAD..origin/main` in its worktree. If there are new commits, commit any unfinished work, merge `origin/main` into the branch, resolve conflicts, check that it builds, and tell the user briefly what came in.
- Commit and push milestones to the feature branch as you go, without asking. A milestone is a step that builds without errors and has been tried in the app when it changes something visible.
- Never merge a branch or push to `main` without asking first.
- Before merging, run `git fetch` and check `git log HEAD..origin/main`. If `main` has new commits, merge them into the branch, resolve conflicts there, and build and test again.
- Squash when merging, so the branch becomes one commit on `main`.
- After the merge is pushed, delete the branch locally and on GitHub, along with its worktree and test notes.
- Then offer to update the user's own Noted: close it normally (never force it), build in the main folder, start it and check that it runs. Ask before closing it.

# Testing a feature

- When a feature is complete or needs to be tested, tell the user:
  - What has changed, in a few plain sentences about what they will see in the app.
  - What to test, as short steps: where to click and what should happen.
  - End with: Type "run" and I start it for you. Below it, give the command for starting it themselves: `cd /mnt/c/git/Noted-<branch> && ./run-feature.sh`
- When the user types "run", run `./run-feature.sh` from the worktree of the feature being discussed, check that it started, and say which window to look for. If several features are ready and it isn't clear which one is meant, ask.
- `run-feature.sh` builds the branch and runs it as `Noted-<branch>.exe` with its own test notes, beside the user's own Noted.
- Never run a feature build on the user's real notes in `c:\tools\backup\noted`.
- Only close test copies you started. Never close `Noted.exe` without asking.

# Releases

- Only make a release when asked, and only on `main`, with `create-new-release.sh`. Its commit and tag are the exception to the feature branch rule. Ask before pushing them.
- Never publish a new executable to `dist` unless the user has said to. That means not running `publish-win-x64.sh` or `create-new-release.sh`, and not adding, replacing or committing an `.exe` in `dist` any other way. Finishing or merging a feature is not a reason to publish.
- Never publish an alpha build to `dist`, not even when asked to publish. Only stable versions (`x.y.z`) go there, and `publish-win-x64.sh` refuses anything else.

# Commits

- Write short commit messages, the way a person would: one plain line saying what changed.
- When telling the user what was done, committed, merged or pushed, or what came in from `main`, show the short hash of each commit with its message, like `87c7645` Make Safe Paste three named areas that are never saved.
- No "Co-Authored-By" line, and no other mention of Claude or AI in commit messages or branch names.
