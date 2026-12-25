# SingularitySupplier · Agent Git & Release Protocol

本目录 `WorkspaceONI/SingularitySupplier/` 为独立公开 Git 仓库（`https://github.com/HeroineOY/SingularitySupplier`）。所有参与本 Mod 开发的 Agent（Gemini / GPT / 其他自动化工具）必须严格遵守以下工作流。

## 1. 仓库边界与安全红线
- 仅在 `WorkspaceONI/SingularitySupplier/` 目录内执行 Git 操作，**严禁**修改游戏本体文件或在游戏根目录初始化 Git。
- 严禁提交任何闭源游戏 DLL、`.zip`、`.mp4`、编译产物 `.dll`、`tools/work/`、超过 3 MB 的非源码大文件，以及本机绝对路径或个人密钥（由 `.gitignore` 与 `.githooks/pre-commit` 双重拦截）。
- 首次克隆或切换环境后，如 `git config --get core.hooksPath` 不是 `.githooks`，先运行：
  ```powershell
  pwsh -NoProfile -File tools/setup-git.ps1
  ```

## 2. 每次修改后的自动化提交与推送规则（核心）
- **禁止碎片化中途自动推送**：不要在编辑半成品或未验证时逐个文件 `commit/push`。
- **验收通过即原子提交推送**：每次完成一个逻辑完整的功能、修复、美术或文档改动后，**统一通过 `tools/ship.ps1` 自动执行“构建 → 校验 → 规范提交 → 推送远端”**，保证 `main` 分支每个提交都可编译、可回归、可一键回滚：
  - **纯 C# 逻辑 / 翻译改动**：
    ```powershell
    pwsh -NoProfile -File tools/ship.ps1 -Message "fix(lens): tighten photon ring warp" -SkipArt
    ```
  - **涉及 `source/*.png` 或美术烘焙脚本改动**：
    ```powershell
    pwsh -NoProfile -File tools/ship.ps1 -Message "art(neutron): tune pulsar jet contrast"
    ```
  - **纯文档 / CI / 仓库配置改动**：
    ```powershell
    pwsh -NoProfile -File tools/ship.ps1 -Message "docs(readme): clarify install path" -SkipBuild
    ```
  - **实验性改动或用户要求暂不推主干**：新建分支（`git switch -c feat/<topic>`）或加 `-NoPush`。
- 提交信息必须符合 **Conventional Commits**（`.githooks/commit-msg` 强制校验）：
  `<type>(<scope>): <summary>`，允许类型：`feat`、`fix`、`docs`、`style`、`refactor`、`perf`、`test`、`build`、`ci`、`chore`、`revert`、`art`。

## 3. 版本发布流程（Tag + GitHub Releases）
1. 同步更新 `SingularitySupplier/mod_info.yaml` 的 `version` 与 `README.md` 变更摘要。
2. 执行全量构建、验证、打 Tag、打包并发布 GitHub Release：
   ```powershell
   pwsh -NoProfile -File tools/ship.ps1 -Message "chore(release): vX.Y.Z" -Tag vX.Y.Z -Release
   ```
   如需同步部署到本地游戏目录测试，可追加 `-DeployLocal`。

## 4. 快速回滚
- 查看已验证历史：`git log --oneline -n 10`
- 安全回滚已推送提交（不改写远端历史）：`git revert <commit-sha> && git push`
- 基于某个已发布版本新建回退分支：`git switch -c fix/rollback v1.4.1`
