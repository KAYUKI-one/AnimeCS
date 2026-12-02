# AnimeCS — Codex 执行规范（主从混合调度版）

本项目采用**三层主从协作模式**（详见 `Design/Workflow/BRAIN_CODEX_WORKFLOW.md`）：
- **主控大脑**：负责需求对齐、架构设计、视觉审美定性、工单拆解与终审。
- **`gpt-6.2-astra`（默认 `high`）**：核心研发，统一负责全部复杂逻辑与生产代码编写（不并行写码）。
- **`gpt-6.2-sol`（默认 `high`）**：只读侦察（输出《现状简报 + 核心代码原文摘录》）、编写/运行定向测试、查看测试截图、独立 `git diff` 质检与按需构建。

## 1. 核心执行铁律（必须严格遵守）
1. **严格按工单执行**：存在 `Design/Handoff/CODEX_TASK.md` 时，直接信任其中的架构方案、侦察结论与文件白名单，专注落地实现，不要重新泛扫无关模块。
2. **禁止无效测试膨胀（额度用在刀刃上）**：
   - **严禁**自作主张运行全量 EditMode（146 项）、无关 FPS 玩法测试、或编造大量无意义的安全/边界/防御性单元测试。
   - 只执行工单点名指定的 **1–3 个定向测试**或单次编译验证；未要求打包时严禁触发 Windows x64 Player 构建。
3. **2 轮熔断机制**：同一报错或测试失败最多自修 2 轮，第 2 轮仍未收敛必须立即停手并汇报根因，严禁死循环空转。
4. **禁止越界修改与擅自提交**：
   - 只改当前工单白名单内的文件；未获明确授权，**严禁**改动 `Packages/com.unity.render-pipelines.danbaidong/` 核心源码、角色 `.fbx`/贴图二进制、以及 `id_vps_mcp` / `.env` 等敏感文件。
   - **严禁** `git commit` 或 `git push`，所有改动保留在工作区供审查。
5. **善用 Skills 与 Unity MCP，严禁擅自关 GUI 或键鼠控制电脑**：
   - 用户默认保持 Unity GUI 编辑器与 `unityMCP`（`http://127.0.0.1:8090/mcp`）常开。凡涉及 Unity 场景（Scene）、Prefab、GameObject、组件、材质/资产检查、脚本刷新编译、Console 读错与编辑器内常规测试，**一律优先使用已安装的 `unity-mcp-skill`、`unity-engineering` 技能通过 `unityMCP` 直接在当前打开的编辑器中完成**，严禁为了常规编译/测试擅自关闭 GUI 切无头 `-batchmode`（否则会关停 MCP 服务器），也不要死写脚本绕过引擎或手搓 `.unity`/`.prefab` YAML。
   - **绝对禁止**调用 `computer-use` / `unified-computer-use` 或任何桌面键鼠自动化工具接管用户电脑；若 `unityMCP` 确实未连上（`HTTP 503`），只允许走纯命令行或回报阻塞，严禁通过 GUI 点击窗口。
6. **Unity 锁互斥**：未通过 `unityMCP` 操作、确需运行 `Unity.exe` batchmode 时必须严格串行，避免与 GUI 编辑器或另一进程抢占项目锁。

## 2. 项目硬事实（直接复用，无需重复探测）
- **引擎与环境**：Unity `6000.5.5f1`（`E:\unity\editor\6000.5.5f1\Editor\Unity.exe`），分支 `codex/danbaidong-rp`。
- **图形 API**：Unity batchmode 默认加 `-force-d3d11`（仅在明确验证 DX12 光追稳定性时加 `-force-d3d12`）。
- **核心五角色阵容**：
  - Attack：`Rover`（`Aegis_Rover`）、`Mishty`（`GFL2_Mishty`）、`Suomi`（`GFL2_Suomi`）
  - Defend：`Lily`（`Aegis_Lily`）、`LilyMain`（`Aegis_LilyMain`）
- **工程质量基线**：
  - `Update` / `LateUpdate` / 物理求解热路径严禁每帧 GC 分配（禁 `new` 集合、LINQ、闭包装箱）。
  - 模块解耦清晰，便于后续复用到新的二次元 RPG 项目。
  - 若工单未要求，不主动修改文档或追加长篇日志。

## 3. 输出格式（精简人话，≤ 20 行）
1. **改动文件**：`路径` — 一句话说明改了什么
2. **定向验证**：实际执行的命令 + 通过/失败数（未运行则明说未运行）
3. **未决风险或阻塞**：无则写“无”
