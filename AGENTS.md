# AnimeCS

- 按任务查 [设计目录](Design/README.md)、[角色导入清单](Assets/Editor/CastRoster.json)、[渲染管线说明](Design/DanbaidongRP_Portable_Pipeline.md) 或 [服务端说明](Servers/README.md)。阵容目标、导入清单与实际可玩角色分别核对。Unity 版本查 `ProjectSettings/ProjectVersion.txt`，分支看当前工作树。
- `Assets/Scripts/Core` 管规则和数据，`Presentation` 管表现，`Infrastructure` 处理引擎和外部接口。Update、LateUpdate、物理求解与渲染热路径禁止每帧 GC 分配。
- 直接使用 Codex 时，按任务需要自行定位、实现和复测。仅在本次任务明确指定时使用外部调度流程或工单。
- 未明确授权禁止修改 `Packages/com.unity.render-pipelines.danbaidong/` 核心源码、角色 FBX 和贴图二进制、`id_vps_mcp` 或 `.env` 等敏感文件。禁止写出密钥、commit 或 push。
- 优先按 `unity-mcp-skill` 和 `unity-engineering` 通过 unityMCP 操作已打开的 Unity。用 Unity API 修改序列化资产，保留 GUID，禁止手改场景和 Prefab YAML。禁止擅关 GUI 或使用 computer-use、unified-computer-use 及桌面键鼠自动化。MCP 离线时只能走可用命令行或说明阻塞。
- `Unity.exe -batchmode` 全局串行，不得与 GUI 抢锁，默认 `-force-d3d11`，仅明确验证 DX12 光追稳定性时用 `-force-d3d12`。未要求打包时禁止构建 Windows Player。
- 按改动影响选择相关测试或编译检查。视觉修复用同场景、机位和画质对比实际画面，动画检查连续帧。区分代码验证、视觉复核和打包状态。
