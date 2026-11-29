# AnimeCS — Codex 执行规范（高性价比、禁无效耗额）

本项目采用**主从协作模式**：架构设计、渲染/视觉排错、任务拆解与最终验收由主控负责；你（Codex）负责**精准、低消耗的代码实现与定向验证**。

## 1. 核心防耗额铁律（必须严格遵守）
1. **严格按工单执行**：如果存在 `Design/Handoff/CODEX_TASK.md` 且用户让你按工单执行，**直接信任其中的根因分析与文件清单**，不要花多轮重新扫描全仓库或重新审计已有管线。
2. **禁止扩大测试范围**：
   - **严禁**运行全量 EditMode（146 项）、FPS 对战/武器/名册测试、或 Windows x64 Player 打包——除非当前任务明确点名要求。
   - 只跑工单或用户**点名指定的 1–3 个定向测试**（例如 `HumanoidSecondaryMotionTests`、`RenderReviewTests`）或编译检查。
3. **禁止越界修改**：
   - 只改当前任务白名单内的文件。
   - 未获明确授权，**严禁**改动 `Packages/com.unity.render-pipelines.danbaidong/` 核心 Shader/管线源码、角色 `.fbx`/贴图二进制、以及 FPS 对战系统代码。
   - **严禁**自作主张 `git commit` 或 `git push`，保持改动留在工作区供主控 `git diff` 审查。
4. **单次收敛，禁止防御性复查循环**：指定验证通过后立即停手汇报，不要为了“保险起见”反复重跑编译、重启编辑器或做额外兜底检查。

## 2. 项目硬事实（直接复用，无需重复探测）
- **引擎与环境**：Unity `6000.5.5f1`（`E:\unity\editor\6000.5.5f1\Editor\Unity.exe`），分支 `codex/danbaidong-rp`。
- **图形 API**：Unity batchmode 默认加 `-force-d3d11`（仅在明确排查 DX12 光追任务时使用 DX12）。如果 GUI 编辑器正占用项目锁，先报告或按任务要求处理，不要盲目死循环重试。
- **核心四角色展示阵容**：
  - `Rover`（`Assets/Content/Art/Characters/Aegis_Rover/`）
  - `Lily`（`Assets/Content/Art/Characters/Aegis_Lily/`）
  - `LilyMain`（`Assets/Content/Art/Characters/Aegis_LilyMain/`）
  - `Mishty`（`Assets/Content/Art/Characters/GFL2_Mishty/`）
- **工程质量基线（遵循 `unity-engineering` 技能）**：
  - `Update` / `LateUpdate` / 物理求解热路径严禁每帧 GC 分配（禁 `new` 集合、LINQ、闭包装箱）。
  - 代码结构清晰、模块解耦，便于后续整体复用到新的二次元 RPG 项目。
  - 若任务涉及文档记录，仅在要求时简短追加 `Design/Handoff/CODEX_HANDOFF.md`。

## 3. 输出格式（精简人话，≤ 15 行）
禁止防御性客套、自我免责声明和流水账。完成任务后只按以下三段汇报：
1. **改动文件**：`路径` — 一句话说明改了什么
2. **定向验证**：实际执行的命令 + 通过/失败数（未运行则明说未运行）
3. **未决风险或阻塞**：无则写“无”
