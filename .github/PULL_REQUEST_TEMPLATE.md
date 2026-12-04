## Summary & Root Cause
- **Related issue(s)**: Closes # / Fixes #
- **Root cause & scope**: Briefly explain why the bug happened or what capability this change adds, and which modules/files are touched.

## Testing Environment & Hardware
- **OS & Architecture**: (e.g., Windows 11 x64, .NET 9)
- **Tested with**:
  - [ ] Unit tests only
  - [ ] Real USB hardware (`VID:PID`, device name, server OS/version):

## AI-Assistance Disclosure
- [ ] No AI tools were used
- [ ] AI tools assisted — I have personally audited every line of the diff for concurrency, protocol correctness, resource cleanup, and edge cases

## Verification Checklist
- [ ] `dotnet test -c Release` passes with 0 failures and 0 skipped tests
- [ ] Concurrency, locks, and handle/resource cleanup (`Dispose()`) audited
- [ ] No swallowed errors or silent fallbacks hiding real failures
- [ ] Regression/unit tests added for the new behavior or bug fix
- [ ] No hardcoded local paths, secrets, tokens, or personal data

> All pull requests require maintainer review and explicit approval before merging.
