# Dynamic Island Workflow & Command Rules

## Build & Publish Restrictions (Strict)
- **Do NOT automatically build or publish:** Never run `dotnet build`, `dotnet publish`, or any compilation/packaging commands unless the user explicitly instructs to do so (e.g. "build", "coba build", "publish").
- **Manual Verification First:** Allow the user to run, test, and verify code changes manually on their machine before any build process is triggered.

## Git Commit & Push Restrictions (Strict)
- **Do NOT execute git commit or git push:** Never execute `git commit` or `git push`.
- The user handles all committing and pushing manually.
- The agent may check status via `git status` or `git diff`, but must never commit or push.
