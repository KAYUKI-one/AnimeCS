# CODEX_TASK — v17: 防穿模关键帧动画/IK/物理碰撞 + 游戏对局全管线同步与阵营均衡 + GitHub/R2 三端一键部署升级

> 遵循 `AGENTS.md` 防耗额铁律：**严禁运行任何 Unity 命令行/测试，严禁执行 `git commit` 或写入任何明文 R2/VPS 密钥到跟踪文件**。允许运行 `E:\blender\blender.exe --background` 重导出动画/模型，以及 `bash -n` / `python` 静态校验。

---

## 任务 1：修复 4 类模型/动画穿模（图 1–4：K 防穿模关键帧 + 骨骼/IK + 背包碰撞体）

### 实测穿模问题清单
1. **图 1 — 索米肩部对讲机天线穿透耳罩 + 后长发穿入背包**：
   - 在 `ArtSource/Blender/danbaidong_character_prep.py`（及 `import_pmx_to_danbaidong.py`）的 `suomi` profile 中实测定位索米左肩对讲机天线顶点/骨骼相对左耳罩的空间位置：在不破坏拓扑与权重的前提下，将天线整体向外侧（+X/-X 远离耳罩方向）平滑偏转约 `9°–12°`（或略微外移并外倾），确保头部各角度转动时天线**绝不穿透白色毛绒耳罩或发带**；重新对 `Assets/Content/Art/Characters/GFL2_Suomi/Suomi.fbx` 执行一次 prep（保持 656 顶点眨眼、平滑法线、UV1 天使环、UV7 描边法线完好）。
   - 在 `Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs`（零 GC！）中：为带有背包/后背大挂件的角色（如检测到 `Suomi` 或 `Bag`/`Backpack` 骨骼/网格在 `UpperChest` 后方时）在 `UpperChest` / `Spine` 后侧自动添加 **背包防穿模球/胶囊碰撞体**（紧贴背包上缘与背面轮廓），让索米金色后长发自然滑过背包上沿与外侧，不再穿进黑色战术背包。
2. **图 2（常态莉莉手臂穿入宽黑裙）& 图 4（莉莉护士跑动右手穿入蓝白裙摆）**：
   - 在 `ArtSource/Blender/anime_showcase_motions.py` 中对 `AnimeIdle`、`AnimeWalk`、`AnimeRun`、`AnimeCrouch`、`AnimePose`（以及如游戏内 `Locomotion.controller` 共用的走跑/待机片段一并核查）执行**手工级防穿模关键帧外展修型**：
     - 增大双臂相对宽裙摆的肩部外展角（Idle 约 `+10°–12°`，Walk/Run 摆臂全程额外向外清障 `+11°–15°` 并配合小臂微外弧），确保**手腕、手掌、手环在所有相位都清晰位于宽大 A 字裙/伞裙外侧**，彻底杜绝图 2、图 4 手臂插进裙摆的问题。
3. **图 3 — 索米跑动双腿/短靴与腿部枪套交叉穿模**：
   - 在 `ArtSource/Blender/anime_showcase_motions.py` 中修正 `AnimeWalk` / `AnimeRun` 的下肢步轨（女性猫步交叉过窄导致小腿、靴筒、右小腿枪套互相穿插）：
     - 约束大腿内收角上限（消除过中线交叉），保证左右膝盖与脚踝在摆动与支撑相位始终保持安全横向间距（最小横向步距 `>= 9–11cm`），同时保持自然轻盈的二次元跑姿、膝盖极向量对齐与水平落地（不内八、不扭脚踝）。
   - 用 `E:\blender\blender.exe --background --python ArtSource/Blender/anime_showcase_motions.py` 重新烘焙 `Assets/Content/Art/Characters/AnimeShowcaseMotions.fbx`，并用 Python 校验脚本实测输出所有帧的最小双踝横向距离、最大脚踝横滚角、以及手臂最小髋部外展 clearance！

---

## 任务 2：将完整 DanbaidongRP 展示渲染管线全面应用到游戏对局（图 5）+ 均衡 5 角色阵营

### 2.1 全游戏渲染管线统一（预演后续迁移到二次元 RPG）
- 检查 `Assets/Scripts/Presentation/Match/`、`Assets/Scripts/Presentation/Characters/`、`Assets/Settings/`、`Assets/Scenes/Gameplay/LocalMatch.unity` 等对局相机、Volume、角色装配代码：
  1. **对局 Global Volume 与光追**：确保游戏实战与靶场地图统一应用与 `RenderReview` 一致的 DanbaidongRP 后处理与阴影管线（`Tonemapping` 保持二次元线性段、`Bloom` Danbaidong 模式默认阈值 `0.75` / 强度 `0.52`、DXR 显卡下支持自动开启光线追踪阴影并复用零 GC 的 **相机真实渲染 4 帧重武装** 机制防切图/进局闪烁，关闭光追时平稳回退 `PerObjectShadow`；`RayTracingSettings` 校准 `rayBias=0.006, distantRayBias=0.030`）。
  2. **游戏内第三人称角色统一 0.20 精细描边与完整表现**：
     - 在 `AppearancePresenter.cs` / `CharacterRig.cs` 装配角色外观时，统一对所有角色的材质应用默认的 **`0.20` 描边倍率**（通过 `MaterialPropertyBlock` 或零 GC 复用块，不污染磁盘 `.mat` 资源，且与 `RenderReview` 的默认 `0.20` 保持 100% 观感一致！），并确保游戏内所有友方/敌方/靶场角色均完整挂载 `CharacterFaceLighting`、`CharacterFringe`、`HumanoidSecondaryMotion` 与 `ShowcaseEyelids`（眨眼），做到“大厅/渲染查看/实战靶场画质零落差”。
  3. 确保 `RenderReview` 进入/退出时不破坏游戏对局的 Volume 与光追状态。

### 2.2 均衡 5 角色阵营分配
- 更新 `Assets/Editor/LilyMainCatalogSetup.cs` 及 `Assets/Content/Data/Characters/*.asset`（`Rover`, `Mishty`, `Suomi`, `Lily`, `LilyMain`）：
  - **进攻方（`Side.Attack` = 0）**：`Rover`（漂泊者）、`Mishty`（米什提）、`Suomi`（索米 · 少前2）
  - **防守方（`Side.Defend` = 1）**：`Lily`（莉莉 · 护士）、`LilyMain`（莉莉 · 常态）
  - 保证 `ContentCatalog.asset` 及 5v5 / 靶场选人、AI 阵营补位均能无报错使用全部 5 位角色。

---

## 任务 3：三端服务端一键 GitHub 拉取部署 + HotUpdate R2 集成 + Windows 傻瓜式自动部署脚本

### 严格安全约束
- **立即将 `id_vps_mcp` 与 `id_vps_mcp.*` 加入 `.gitignore`**，防止 VPS 私钥被推送到 GitHub！
- **严禁将任何明文 R2 令牌/S3 密钥或 SSH 私钥内容写入任何代码/文档！**

### 改动要求
1. **`Servers/HotUpdate/Program.cs`**：
   - 增加可选环境变量 **`ANIMECS_R2_PUBLIC_URL`**（例如 `https://pub-4938084b4abb4b318982e33120b3d2dc.r2.dev`）：
     - 若配置了 `ANIMECS_R2_PUBLIC_URL`，`GET /v1/manifest` 与 `GET /v1/blobs/{hash}` 自动 `302` 重定向至 `${ANIMECS_R2_PUBLIC_URL}/v1/manifest` 和 `${ANIMECS_R2_PUBLIC_URL}/v1/blobs/{hash}`（未配置时保持原有本地磁盘读取，完全向后兼容！）。
     - 同时在说明中明确：客户端也可以直接把 `animecs-services.json` 的 `updateUrl` 填成 R2 公共地址，无需经过 VPS 转发流量。
2. **`Servers/deploy/deploy-vps.sh`**：
   - 升级支持 **直接从 GitHub 拉取 `Servers/` 目录（无需手动上传代码！）**：
     - 新增参数 `--from-github [REPO_URL]`（默认 `https://github.com/KAYUKI-one/AnimeCS.git`）和 `--branch [BRANCH]`（默认 `codex/danbaidong-rp` 或 `main` 自动探测）；当脚本脱离本地仓库独立运行时（如 `curl -fsSL ... | sudo bash -s -- ...` 或仅拷贝单脚本），自动用 `git clone --depth 1 --filter=blob:none --sparse` 仅拉取仓库的 `Servers/` 目录到 `/opt/animecs/src`，大幅节省 VPS 磁盘与流量！
     - 支持 `--r2-public-url <URL>` 直接写入 `/etc/animecs/animecs.env` 的 `ANIMECS_R2_PUBLIC_URL` 与输出 JSON。
3. **新增 Windows 傻瓜式一键部署到 VPS 脚本 `Servers/deploy/deploy-from-windows.ps1`**：
   - 直接读取项目根目录下的 **`id_vps_mcp`**（自动修正 Windows SSH 私钥权限提示，使用 `ssh -i id_vps_mcp`），用户只需运行一行：
     `.\Servers\deploy\deploy-from-windows.ps1 -VpsIp <服务器IP> -User root -Role all -R2PublicUrl "https://pub-4938084b4abb4b318982e33120b3d2dc.r2.dev"`
   - 支持两种模式：默认直接让 VPS 从 GitHub 拉取 `Servers/`（`-FromGithub`），也支持 `-UploadLocal` 用 `scp -i id_vps_mcp` 直接把本机 `Servers/` 打包上传并执行部署（即使尚未 push 到 GitHub 也能立刻一键上线！）。
4. **更新 `Servers/README.md`**：
   - 用最直白的中文写清：① 为什么不用手动传文件（支持直接从 GitHub 拉取或本机一键 SSH 推送）；② 热更新与 R2 的两种接入方式（直连 R2 公共 URL 省流量 vs 通过 HotUpdate 配 `ANIMECS_R2_PUBLIC_URL` 转发）；③ Windows 端两条一键命令（上传 5 模型到 R2 + 用 `id_vps_mcp` 一键部署 VPS）。

---

## 交付与边界
- 完成后对动画做 Blender Python 数值验收（最小双踝间距、最大脚踝横滚、肩部外展角），对 `deploy-vps.sh` / `run-battle.sh` 做 `bash -n`，对 `HotUpdate` 做 `dotnet build`（若本机有 dotnet）或语法检查，严禁运行 Unity 命令行或 `git commit`。
- 按 `AGENTS.md` 三段式精简汇报。
