# DanbaidongRP 二次元角色渲染与导入移植指南（通用模板）

本管线基于 [DanbaidongRP (urp17)](https://github.com/danbaidong1111/DanbaidongRP) 官方文档构建，实现了从 **Blender 模型预处理（分材质/球形法线/UV1-UV2/光滑描边法线/Face SDF）** → **Unity 材质与贴图自动化（sRGB ShadowRamp / 各向异性 HairSpecTex / Albedo 智能 PBRMask / 微细节法线 / 刘海投影 FringeShadow）** → **渲染器与后处理（PerObjectShadow / SubSurface 阴影散射 / GranTurismo Tonemapping / BloomDanbaidong）** 的完整闭环。

整套工具 **零项目业务耦合**，可直接复制到任意 Unity 6（URP 17 / DanbaidongRP）二次元 3D 项目中复用。

---

## 一、移植到新项目需要复制的文件清单

将以下 4 部分复制到目标 Unity 6 项目中即可：

1. **渲染管线包（完全离线自包含）**
   - `Packages/com.unity.render-pipelines.danbaidong`
   - `Packages/com.unity.render-pipelines.danbaidong-config`
   - 在目标项目 `Packages/manifest.json` 中添加：
     ```json
     "com.unity.render-pipelines.danbaidong": "file:com.unity.render-pipelines.danbaidong",
     "com.unity.render-pipelines.danbaidong-config": "file:com.unity.render-pipelines.danbaidong-config"
     ```
   - 注意：`PerObjectShadowProjector.cs` 已修复 `UNITY_EDITOR` 条件编译与运行时 fallback，可直接打包 Standalone Player；`PBRToonStockings.shader` 已补齐 `Lambert()` 物理漫反射归一化。

2. **渲染管线与后处理预设（直接复制并在 Graphics / Quality 中指定）**
   - `Assets/Settings/Danbaidong_PC.asset`（RenderPipelineAsset：`m_POShadowExcludeLayer = Layer 1`、4096 主阴影、2048 PerObjectShadow、Linear 色彩空间）
   - `Assets/Settings/Danbaidong_PC_Renderer.asset`（RendererData：已挂载 `PerObjectShadowFeature`）
   - `Assets/Settings/RenderReviewVolume.asset` / `Assets/DefaultVolumeProfile.asset`（VolumeProfile：已配置 `GranTurismo Tonemapping`、`BloomDanbaidong`、`Shadows(SubSurface)`、`ColorAdjustments`）

3. **Blender 通用预处理脚本**
   - `ArtSource/Blender/danbaidong_character_prep.py`（支持 Blender 4.x / 5.x 无头批处理，NumPy 向量化，15 万面模型仅需 ~4 秒）

4. **Unity 通用角色配置工具（无 `AnimeCS` 依赖）**
   - `Assets/Editor/DanbaidongCharacterPipeline/`
     - `DanbaidongLookMaps.cs`（生成 sRGB 4-band ShadowRamp、512×512 各向异性 `AnimeHairSpec.png`、Albedo 智能 `PBRMask`、布料/金属微细节法线）
     - `DanbaidongMaterialPreset.cs`（自动识别中/日/英材质名角色部位并配置 `Base/Face/Eye/Hair/Stockings/Transparent` 参数与关键字）
     - `DanbaidongCharacterSetupTool.cs`（一键菜单 `DanbaidongRP/Character Setup/Prepare Selected Character FBX` + Unity MikkTSpace 光滑法线烘焙 + 自动刘海投影提取）

---

## 二、导入任意新二次元 / MMD 模型的标准 3 步流程

### 第 1 步：Blender 预处理（修复法线 / UV / 顶点色 / Face SDF）

若源模型是 `.pmx` / `.pmd`，先在 Blender 中使用 `MMD Tools` 导入并导出为 `.fbx`（或在 Blender 中直接执行脚本处理 `.fbx`）：

```powershell
blender -b --python ArtSource/Blender/danbaidong_character_prep.py -- ^
  "输入模型.fbx" ^
  "Assets/Characters/NewChar/NewChar.fbx" ^
  --actor NewChar ^
  --profile generic
```

脚本会自动完成：
- **UV1 / UV2**：脸部/眼部/睫毛生成对称正面 Face SDF 投影 UV；头发生成环绕头部的圆柱投影 UV1（供 `PBRToon/Hair` 采样 `_HairSpecTex` 天使环高光）。
- **风格化法线**：头发混合球形法线（默认 `0.62`）、脸部轻度柔化球形法线（默认 `0.35`），保留所有 Shape Keys（BlendShapes）与骨骼权重。
- **光滑描边法线与分部位描边权重**：向量化烘焙角度/面积加权光滑法线到顶点色 RGB，并把分部位描边宽度遮罩写入顶点色 Alpha（脸/眼/睫/纱 = `0.0`，皮肤/丝袜 = `0.6`，头发 = `0.72`，布料/金属 = `0.88–0.90`）。
- **512×512 Sculpted Face SDF 与眼部锚点**：输出 `NewCharFaceSDF.png`（R=方向光 SDF，G/B=鼻梁微高光，A=遮罩）与 `NewCharFace.txt`。
- （可选）若模型把睫毛/皮肤/丝袜混在同一材质槽，可像 `--profile lily` 一样按 UV/高度区间拆分独立材质槽，以获得 `EyelashOutter` 透刘海和 `PBRToon/Stockings` 丝袜菲涅尔质感。

### 第 2 步：Unity 一键配置材质、光滑法线与刘海投影

1. 将处理后的 `.fbx`、贴图、`*FaceSDF.png`、`*Face.txt` 放入 Unity 角色目录（例如 `Assets/Characters/NewChar/`）。
2. 确保 `ModelImporter` 满足：`Normals = Import`、`Tangents = Calculate MikkTSpace`、`Import Vertex Colors = true`（工具会自动校验）。
3. 在 Project 窗口选中该 `.fbx`，点击顶部菜单：
   **`DanbaidongRP -> Character Setup -> Prepare Selected Character FBX`**
4. 工具会自动：
   - 用 Unity 真实 MikkTSpace 切线空间重新校准光滑法线到 `UV4` 与顶点色 RGB（同时保留 Blender 烘焙的 Alpha 描边宽度），彻底避免左右手坐标系翻转造成的描边断裂；
   - 根据材质名自动分配 `Face / Eye / Lash / Hair / Skin / Cloth / Leather / Metal / Stockings / Transparent` 着色器与参数；
   - 生成 **sRGB** `ShadowRamp`（哑光部位高光通道全黑，彻底消除硬塑料感）、`AnimeHairSpec.png`、Albedo 智能 `PBRMask`（自动区分哑光布料、微缎面皮革与高光金银金属扣）和布料微细节法线；
   - 从前发网格提取 `NewCharFringe.asset` 与 `HairFringe.mat`。

### 第 3 步：场景灯光与运行时组件

1. **主方向光（Directional Light）**：
   - `Intensity` 设为物理值 `2.8 – 4.0`（因 `PBRToon` 漫反射乘以 `Lambert() = 1/PI`）。
   - 开启 `Custom Shadow Layers`，`Shadow Rendering Layers` 仅勾选 `Layer 1 (MainLightShadows)`，场景地面/环境开启 `Layer 0 + Layer 1`。
2. **角色实例挂载组件**：
   - 挂载 `PerObjectShadowProjector`（调用 `CollectRenderers()`，会自动剥离角色 `Layer 1` 防止粗精度主阴影产生棋盘格自阴影噪点，仅使用 2048 精细逐物体阴影）。
   - 挂载 `CharacterRenderHelper`（DanbaidongRP 内置）或项目的头部朝向更新脚本，将 `_FaceFrontDirWS` / `_FaceRightDirWS` / `_HeadCenterWS` 同步给脸部、眼部与 `Fringe shadow` 子网格。
3. **全局后处理 Volume**：
   - 使用配置好的 `VolumeProfile`：`Tonemapping = GranTurismo`、`Bloom = BloomDanbaidong (threshold ~0.88–0.92, intensity ~0.26–0.32)`、`Shadows (rayTracing=false, perObjectShadowPenumbra=0.14, shadowScatterMode=SubSurface)`。

---

## 三、新角色逐模型后处理与入库标准 SOP（可复用至任意二次元 RPG 新项目）

> **核心经验**：DanbaidongRP 本身已足以达到鸣潮 / 少前 2 级别的二次元渲染质感；绝大多数“塑料脸、硬卡片手、黑块阴影、灰塑料丝袜、发顶灰横条”都源于**源模型在导入前未做对应材质拆分、法线/UV 校准、RMO 清洗或动作骨骼适配**。导入每一个新角色（无论来自 UE / 鸣潮 / 少前 2 / MMD PMX / VRoid）时，按以下 6 步清单逐项核查即可稳定复现同等品质：

### 1. 材质槽拆分（最关键！禁止皮肤/睫毛/丝袜混在 Cloth 图集中）
在 Blender 中检查角色每个材质对应的贴图：
- **眼睛 (`Eye`)**：必须独立材质槽（如 `Rover_T01`、`Lily_T00`、`Mishty_Eye_01`），绝不能落入 `Cloth`；若存在眼睑半透明叠加层（如 `Mishty_Lash_04` / `eyeblend`），使用 `DanbaidongRP/PBRToon/Transparent` + Premultiplied Multiply (`Blend DstColor OneMinusSrcAlpha`, `ZWrite Off`)。同时在 Blender 预处理阶段将眼球法线做 **88% 朝前微仰融合 (`eye_normal_blend = 0.88`)**，并在材质预设中关闭镜面环境反射（`_Smoothness = 0.08`、`_IndirSpecIntensity = 0.03`、`_IndirDiffUpDirSH = 0.55`、`_ShadowStrength = 0.22`），避免仰视镜头时眼白反射深色地面出现“发灰发脏”而与面部肤色脱节。
- **睫毛 / 眉毛 (`Lash`)**：若混在脸部图集里（如 `Lily_T01`、`Rover_T02`），按岛屿/UV 拆分为 `<Actor>_Lash`，启用 `FLAG_EYELASH` 与 `CharacterTransparent` 透刘海通道。
- **身体裸露皮肤 (`Skin`)**：**逐张检查上衣/躯干图集是否藏有手臂、手掌、脖颈或大腿皮肤**（例如 `Rover_T03` 的右前臂与脖颈、`Lily_T03` 的手臂与双手、`LilyMain_Skin` 的胸颈与双手）！必须拆分为 `<Actor>_Skin` 并赋予 `SkinRamp`（暖蜜桃珊瑚血色 SSS 过渡带），否则手和手臂会吃冷灰布料 Ramp 变成“硬塑料假手”。
- **白丝 vs 黑丝 (`WhiteStockings` / `Stockings`)**：拆分为 `<Actor>_Stockings`。**严禁跨连续大腿网格在中间斜切三角面**（若原生贴图本身就是全腿渐变丹尼尔半透白丝，如 `LilyMain`，应将整条腿连续网格统一划归 `Stockings`）。系统会按贴图平均明度（`> 0.58`）自动识别白丝并应用**能量守恒的 `<= 1.0` 珍珠丝绒菲涅尔**（中心透柔暖肤色 `0.95/0.93/0.92`、边缘柔珍珠白 `1.00/1.00/1.03`、`_BaseColor <= 1.02`、低光滑度亚光 `_Smoothness = 0.10`），彻底避免亮底贴图二次相乘导致的过曝荧光对比度。

### 2. 法线、UV 通道与顶点色光滑描边（Blender `danbaidong_character_prep.py`）
- **保留全部 Shape Keys 与原生动画**：如果角色本身兼任动画供体（如 `Rover.fbx`），脚本会自动剥离重复 `Skeleton|` 前缀并无损保留所有嵌入动画与 BlendShape。
- **脸部球形法线平滑 + 512×512 Sculpted Face SDF + 眼球朝前法线**：消除男性/棱角模型下颌线多边形硬切阴影（默认 `face_normal_blend = 0.34–0.42`），把正面 SDF UV 写入 `UV1/UV2`，同时将 `eye` 网格法线 88% 柔和融合为朝前微仰方向，保证任意俯仰角下眼白通透明亮。
- **按角色实测几何校准的天使环高光（严禁仅凭文件名盲目套用）**：
  - **原生 UV0 `HairSpec` 需逐模型验证**：像鸣潮 `Lily` / `LilyMain` 的 `Bangs_Hi/Hair_Hi` 是专画在 UV0 额前发束上的细腻天使环，可设 `use_native_hair_spec = True`，并在 Unity 中压柔为柔和丁香半透光泽（`_SpecColor = (0.46, 0.41, 0.56)`, `_BlinnPhongPow = 6.5`, `_SpecMinimum = 0.055`, `_AnisotropicSlide = 0.008`），绝不能开 `> 1.0` 过曝死白；
  - **异源 UV 贴图（如少前 2 `Mishty`）或无原生贴图（如 `Rover`）**：实测角色真实头部高度（眼线 `eye_z`、帽檐/额发区间、发冠高度），在 `PROFILES` 中标定独立的 `hair_band_offset` 与 `hair_band_height` 并开启 `ForceCylindricalHairSpec = true`，确保天使环严格贴合各自帽檐与发流、绝不在头顶发缝错位出现白条。
- **顶点色光滑描边 (`SN_VertColor`)**：Blender 写入分部位描边宽度遮罩到 Vertex Color Alpha，Unity `CharacterOutlineImport` 再按 MikkTSpace 重算切线空间光滑法线到 RGB + UV4，确保零断线。

### 3. 贴图与原生 PBR/RMO 清洗（`DanbaidongLookMaps.cs`）
- **Skin / Face / WhiteStockings 的原生 RMO 清洗**：UE / 少前 2 等引擎导出的 `*_RMO.png`（R=Roughness, G=Metallic, B=AO）在皮肤区域粗糙度常偏低（0.45–0.60），直转 Smoothness 会让皮肤像反光塑料人偶。管线会自动将皮肤/白丝的 `Metallic` 归零并将 `Smoothness` 压限在 `0.06–0.18` 丝绒区间，同时保留原有 AO 锁骨/指缝立体感。
- **Ramp 贴图必须保持 `sRGBTexture = true`、`Uncompressed`、`Clamp`**；`FaceRamp` / `SkinRamp` 保持宽暖珊瑚桃粉 SSS 过渡带 + 温和 `_ShadowSmoothNdotL`（`Face = 0.09`, `Skin = 0.11`）+ 细腻暖棕描边（宽度 `0.48`），营造真实二次元“肉感”而非蜡黄或灰塑料。

### 4. 刘海投影（`FringeShadow`）与自然眨眼（`ShowcaseBlink`）
- 确认角色目录含 `<Actor>Face.txt` 与 `<Actor>FaceSDF.png`，并在 `CharacterFringeBake.cs` 登记前发材质名以烘焙 `<Actor>Fringe.asset`。
- 若模型不含闭眼 BlendShape，在 `ShowcaseEyelids.cs` 登记 `<MeshName>` 与眼/脸材质及眼眶横向范围（米），重导 FBX 即自动生成 `ShowcaseBlink` 并在 `AnimeShowcaseBake.cs` 绑定非对称快闭慢睁 + 双眨眼曲线。

### 5. 防穿模二次物理检查（`HumanoidSecondaryMotion.cs` / `SecondaryMotionSolver.cs`）
- 头发按 Head 局部空间自动分为 `FrontBang`（挂载面部平面限位器防穿眼）、`SideLock`（收紧鬓角摆幅防穿脸颊）、`BackHair`（挂载胸背平面防转身穿胸），搭配根-梢阻尼梯度与相邻发束耦合。
- 上臂与三角肌胶囊保护露肩袖与装饰链；膝下/脚踝小飘带自动应用低摆幅高阻尼（`swing <= 4.5°`）防止 180° 急转飞甩。
- **MMD/PMX 骨骼避坑**：转换 PMX 时检查脚底/鞋子是否有饰品顶点绑定到了 MMD IK 辅助骨（如 `leg_IKP` / `Bone_B24`），并清理被 Unity 自动误映射为 `Jaw` 的发链骨。

### 6. 动作库与手部解剖姿态（`anime_showcase_motions.py`）
- 所有展示动作统一导出为标准 Humanoid 供体（`AnimeShowcaseMotions.fbx`），可跨体型复用到任意新角色。
- 手指弯曲必须沿**手部局部掌心屈曲轴**（`hand_rot @ (0, ±1, 0)`）自然递增弯曲（食指轻展、中指微曲、无名指与小指柔和收拢），避免世界轴误旋导致僵硬平板手。

---

## 四、常见问题排查清单（防止“硬塑料”、发顶灰条和阴影噪点）

| 症状 | 根本原因 | 正确配置 |
| --- | --- | --- |
| 角色整体发白、脸部泛白 | 多路光照叠加超过 `1.0` + GT Tonemapping 逐通道高光去饱和 | 棚拍主光 `1.52`（3/4 人像角度 `146°`）、`_SelfLight = 1.40`、GT `contrast = 0.98` |
| Bloom 滑块怎么调都没反应 | Danbaidong Bloom v2 会先做 `1 / (1 + 0.22*L)` 压缩再减去 `threshold`；若 `threshold = 1.42` 几乎没有像素能通过预滤 | `RenderReviewVolume` 使用 `threshold = 0.78`、`preFilterScale = 1.8`、`intensity = 0.22`，并同时开放 **Bloom 强度** 与 **Bloom 阈值** 滑块 |
| 头发顶部出现固定不变的斜向硬分界线 | `hair_sphere_blend` 过高（`0.60`）+ 头发 `_ShadowSmoothNdotL` 过陡（`0.34`，SigmoidSharp 呈刀切）把头顶法线抹成了刚性球面赤道线 | 降低 `hair_sphere_blend = 0.30` 保留发束体积起伏，同时将 Hair `_ShadowSmoothNdotL = 0.14`、`_ShadowOffset = 0.38`，配合 3/4 棚拍光位 |
| 天使环过亮死白或在头顶发缝错位 | 对原生 UV0 `HairSpec` 给了过高的 `_SpecColor (>1.0)` 与低 `_BlinnPhongPow`；或对 UV 布局跨发缝/带硬截断的异源贴图（如 GFL2 `Mishty`）强行套用原生 UV0 | **逐角色实测几何校准**：验证通过的原生贴图（`Lily`/`LilyMain`）柔化至 `_SpecColor = (0.46, 0.41, 0.56)`、`Pow = 6.5`、`Min = 0.055`；异源/无贴图角色（`Mishty`/`Rover`）按实测眼线与帽檐高度单独配置 `hair_band_offset / height` + `ForceCylindricalHairSpec` |
| 复杂多层礼服/长袖/头纱（如 `LilyMain`）剧烈穿模或高频抽搐 | ① PMX 导出把紧身根环/小金属扣也标为物理骨，且按单骨顶点数判空导致长链中途断裂成悬浮孤骨；② 运行时邻居耦合只覆盖 `Hips` 挂点，遗漏 `Spine`/`UpperArm`/`Head` 挂点的多层长裙/宽袖/头纱 | ① PMX 导入阶段改用 `subtree_verts` 保全链连续并冻结紧身根环/挂饰为刚性 `Bone_`，仅放行真正悬垂的裙片/长袖/头纱链；② `HumanoidSecondaryMotion` 对所有躯干/肩臂/头部锚点启用**全挂点邻居片耦合** + 长链深度归一化摆幅预算 + 宽袖专用沉稳垂坠配置 |
| 旋转/仰视视角时眼白发灰发暗与皮肤脱节 | 眼球保留球形法线（下半球朝下指向深色地面）+ 镜面高光 `_Smoothness = 0.62` / `_IndirSpecIntensity = 0.42` + 默认陡峭 `_ShadowSmoothNdotL = 0.34` | Blender 烘焙 **88% 朝前微仰眼球法线**；`Eye` 材质改为低反射通透象牙质感（`_Smoothness = 0.08`、`_IndirSpecIntensity = 0.03`、`_IndirDiffUpDirSH = 0.55`、`_ShadowSmoothNdotL = 0.11`、`_ShadowStrength = 0.22`）与专属暖象牙 `EyeRamp` |
| 丝袜过曝对比刺眼、大腿锯齿硬切线或橙色竖条 | ① 连续大腿网格被按 UV 行跨三角面硬切；② 白丝贴图本底已高明度却叠加 `>1.15` 菲涅尔色导致泛白强对比；③ 裸腿 `SkinRamp` 饱和度偏橘 | 连续全腿网格整体归入 `WhiteStockings` 不做中段硬切；改用能量守恒 `<= 1.0` 菲涅尔（内 `0.95/0.93/0.92`、外 `1.00/1.00/1.03`、`_BaseColor = 0.96–1.02`）+ 柔和淡紫珠光 `WhiteStockingsRamp` + 去橘柔化 `SkinRamp` |
| 全身视角或高分辨率开启光线追踪闪烁/背景闪黑 | ① **D3D12 单轴硬件上限 `65,535` 溢出**：`ScreenSpaceDirectionalShadows.compute` 与 `DeferredLighting.compute` 把 `4 组/tile` 全部累加到 `g_DispatchIndirectBuffer[0]`（X 轴）；在 `2× 采样 × 125% = 4000×2472` 下最坏达 `155,000` 组，只要有效像素覆盖 `> 42.3%` 即爆掉 DX12 `65,535` 上限，导致背景（Deferred）和角色阴影降噪（Accumulate/EAW）同步丢调度狂闪；② 此前 CPU `buffer.SetData` 竞态且漏声明 `dispatchRaysIndirectBuffer` RenderGraph 屏障；③ 双重超采样把像素量顶到 5K | ① 将间接调度从 `{4 * tileCount, 1, 1}` 改为 **`{tileCount, 4, 1}`**（X 轴上限提升 4 倍直达完整 5K）并补全屏幕边界检查；② RenderGraph 池化缓冲 + GPU `cmd.SetBufferData` 清零 + `builder.UseBuffer(dispatchRaysIndirectBuffer, ReadWrite)`；③ `RenderReviewStage.Resize()` 按 URP `renderScale` 折算像素上限（≤ 450 万像素）避免双重超采样；④ 开光追时关闭 `PerObjectShadowProjector` 并设 `characterLayerMask = 1 << _layer` |
| PMX 模型导入后腿不动或手腕绑定报错 | MMD 带 `D` 变形骨的模型中 `左足/右足` 是零权重 IK 骨，真正蒙皮的是 `左足D/右足D`；Unity 自动映射也会把 `wrist_twist` 误认成 `LeftHand` | `import_pmx_to_danbaidong.py` 按实际蒙皮顶点数优先映射 `左足D/右足D/左ひざD/右ひざD` 且四指使用 `１/２/３`；Unity `ModelImporter` 使用显式 `HumanBone` 绑定并剥离 `Jaw` |
| 皮肤像硬塑料 / 灰泥缺乏“肉感” | 手/臂皮肤混在 Cloth 槽未拆分；或 SkinRamp 缺乏暖珊瑚桃 SSS 血色带；或原生 RMO 光滑度过高 | 拆分 `<Actor>_Skin`；使用暖桃珊瑚 `SkinRamp` + `_ShadowSmoothNdotL = 0.11` + 清洗 RMO `smoothness <= 0.18` |
| 脸部下颌线呈块状多边形硬阴影 | 模型未跑 Blender 球形法线柔化与 Face SDF，退化为普通网格法线 | 跑 `danbaidong_character_prep.py` 生成球形法线 + `FaceSDF.png` + `Fringe.asset` |
| 白丝变成灰暗塑料管 | 误套用黑丝边缘变暗参数与高光滑度 | 归类为 `WhiteStockings`（中心暖粉透肤 + 边缘雪白叠加 + 低光滑度 `0.08–0.15`）；连续大腿网格拆分时中心亮度对齐皮肤避免接缝跳变 |
| 脖子/衣领/裙摆出现棋盘格噪点 | 角色同时投射到粗精度主阴影（Layer 1）或 `_ShadowSmoothScene` 过大 | 角色剥离 `Layer 1` 仅用 PerObjectShadow，`perObjectShadowPenumbra = 0.24`，`_ShadowSmoothScene = 0.16` |
| ShadowRamp 颜色发白失真 | Ramp 贴图导入误关了 `sRGBTexture` | Ramp 必须保持 `sRGBTexture = true`、`Uncompressed`、`Clamp` |
| 脸部 SDF 光影方向不对 | 传入的头部基准 Transform 未对齐角色正前方 `+Z` | 用与角色根朝向对齐的 `HeadMount` 子物体提供 `forward/right` |
| Editor 正常但打包后黑屏 (`CheckPostProcessForDepth` 空引用) | Unity 6000.5 Player 构建仅从 `DefaultVolumeProfile.asset` 加载已注册的 `VolumeComponent` 类型 | 确保 `DefaultVolumeProfile.asset` 包含全部 `VolumeManager.instance.baseComponentTypeArray` 组件类型（共 30 个） |
