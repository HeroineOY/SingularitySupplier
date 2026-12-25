## 变更摘要 / Summary
-

## 验证清单 / Verification Checklist
- [ ] `pwsh -NoProfile -File build.ps1` (or `-SkipArt` for C#-only edits) passed with 0 errors
- [ ] `pwsh -NoProfile -File tools/verify.ps1` passed (`OrderChecks` + KAnim/atlas/route checks)
- [ ] Commit messages follow Conventional Commits (`feat:`, `fix:`, `docs:`, etc.)
- [ ] No `.zip`, `.mp4`, `.dll`, or Klei game files staged
- [ ] Updated `SingularitySupplier/mod_info.yaml` & `README.md` if releasing a new version
