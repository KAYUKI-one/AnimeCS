# Codex 接续开发交接与提示词记录（`codex/danbaidong-rp`）

> 最后更新：2026-11-29（已完成 v14：Codex 只读排查+施工闭环，根治 DX12 高分 `65,535` 间接调度溢出闪黑/闪影、彻底修复动捕后脚踝 178° 扭曲、消除漂泊者脸颈色差、优化莉莉麻花辫与常态莉莉外纱裙层间距，并在支持光追的显卡默认启用轻量 DXR 阴影；D3D11 6/6 + 高分动态运镜 DX12-RT 1/1 全部通过）

## 最新状态速览（v14）
- **方案 A（只读排查 + 精准施工）完全成熟**：本轮先派 Codex (`gpt-6.2-sol high`, `--sandbox read-only`) 一次性完成 4 项深度源码/RGB/骨骼测量，再派工单精准修改 11 个白名单文件（86k tokens，零越界、零冗余测试），大幅节省主控额度。
- **v14 四项根治修复**：
  1. **DX12 硬件光追高分闪烁根治（RTX 5070 实测 `5.00 ms` ≈ 200 FPS，比非光追 `6.53 ms` 更快！）**：
     - 抓出 DanbaidongRP 在 2.5K/4K 下的硬件级真因：`DeferredLighting` 与 `ScreenSpaceDirectionalShadows / Denoiser` 原先按 `{4 * tileCount, 1, 1}` 塞进 X 轴，在 `3200×1978 × 125%`（38,750 tile）下高达 `155,000` 组，撞爆 D3D12 单轴上限 **`65,535`** 导致角色阴影与背景齐闪。现已全部重构为 **`{tileCount, 4, 1}` 二维间接调度**（上限翻 4 倍直达 5K）并补全边缘线程边界保护，同时在 [RenderReviewStage.cs](file:///E:/project/AnimeCS/Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs) 按 URP `renderScale` 折算内部像素预算（≤ 450 万像素）消除双重超采样，并在支持 DXR 的显卡上**默认开启轻量 DXR 阴影**。
     - 高分动态运镜实测：`rt=2146×1341 @ 1.25x`（内部 `2682×1676`），`worstFrameLumJump = 0.00001`、`worstMeanPixelDiff = 0.00006`、`minOrbitLum = 0.4578`（全角度零黑帧）、`msRtOn = 5.00ms` vs `msRtOff = 6.53ms`。
  2. **动捕走路/跑步脚踝扭曲根治（`178.6° → 3.3°`）**：[anime_showcase_motions.py](file:///E:/project/AnimeCS/ArtSource/Blender/anime_showcase_motions.py) 将 `Foot` 第二基准轴由易与后蹬脚轴共线的 `+Z` 改为小腿解剖学侧向轴 `shin_left = knee_pole.cross(u_shin)`，侧面走/跑截屏确认后脚靴跟自然平顺、零侧翻。
  3. **男漂泊者下颌脸颈色块分界消除**：实测源贴图肤色一致，已在 [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs) 与 [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs) 统一 `FaceRamp`/`SkinRamp` 色温明度、`_BaseColor` 压白保护、`_ShadowStrength = 0.74`、`_IndirDiffIntensity = 0.38` 并降低皮肤 `_DirectOcclusion = 0.10`，侧面下颌过渡完全连贯无接缝。
  4. **莉莉左前麻花辫 & 常态莉莉裙摆/飘带精修**：[import_pmx_to_danbaidong.py](file:///E:/project/AnimeCS/ArtSource/Blender/import_pmx_to_danbaidong.py) 将常态莉莉外层星空纱裙顶点径向外推 `+4.5 mm` 消除静止态腰口 24 对相交面；[HumanoidSecondaryMotion.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs) 为莉莉左胸前发辫挂载胸前平面屏障并收紧摆幅，同时放宽裙链邻接耦合至 `5 mm` 同步内外裙层、收紧胸前双白飘带防止硬翘。
- **验证状态**：`LilyMain` 重导 + `RebuildFourCharacterRoster` + `AnimeShowcaseBake.Rebuild` 全 `ExitCode = 0`；D3D11 PlayMode **6/6 通过** + DX12 高分动态运镜光追 **1/1 通过**，四项问题均已逐一对照截图肉眼确认根治。

---

## 一、早期已完成里程碑（v1–v6 历史归档）

1. **DanbaidongRP 最小侵入修复（仅 4 个文件 +42/-8 行，全部是 Unity 6000.5 兼容与打包修复，未魔改核心渲染逻辑）**：
   - `PerObjectShadowProjector.cs`：`#if UNITY_EDITOR` 保护 + 运行时 fallback + 自动剥离 Layer 1 粗阴影 + 排除不投阴影网格。
   - `UniversalRenderPipelineGlobalSettings.cs` + `Danbaidong_GlobalSettings.asset`：修复 Unity 6000.5 版本号 `10` 与 `k_LastVersion == 8` 拦截 Player Build。
   - `UniversalRenderPipeline.cs` + `DefaultVolumeProfile.asset`：补全全部 30 个受支持的 `VolumeComponent` 类型 + `CheckPostProcessForDepth` 判空，彻底解决打包后黑屏。
   - `PBRToonStockings.shader`：补齐漏乘的 `Lambert()` 漫反射归一化。

2. **v6 整体视觉和谐度、柔和肤质、着色描边与眼部修复（对标蓝色星原 / DanbaidongRP 示例）**：
   - **彻底修复米什缇眼部异常 (`Mishty_Lash_04`)**：定位到 `c_Mishty_slg_eyeblend.png` 是带透明通道的眼睑叠加层（之前被误归类为不透明 `Face` 导致白色色块遮挡上半眼球）；现改为 `DanbaidongRP/PBRToon/Transparent` + Premultiplied Multiply (`Blend DstColor OneMinusSrcAlpha`, `ZWrite Off`, `RenderQueue = Transparent`)，并同步修正 `DanbaidongMaterialPreset.InferRole` 与 `ArtSource/Blender/import_pmx_to_danbaidong.py` 对 `eyeblend` 的自动分类；同时将 `Eye` 默认 `_ParallaxScale` 设为 `0`，并重新截取清晰眼部的 `Assets/Content/UI/Portraits/MishtyIcon.png`。
   - **柔和瓷感皮肤、消除肩部过曝与生硬橙色阴影**：全面提亮柔化 `DanbaidongLookMaps.cs` 的 8 张 sRGB Ramp（`FaceRamp` 深暗部 `0.90/0.80/0.83`、`SkinRamp` `0.86/0.75/0.78`、`HairRamp` `0.62/0.60/0.76`、`ClothRamp` `0.64/0.66/0.78`）；降低皮肤 `_ShadowStrength` (`0.72`)、`_ShadowSmoothNdotL` (`0.24`)、`_DirectRimWidth` (`0.30`) 与 `_SelfLight` (`1.90`)，彻底消除肩膀亮白光边与生硬暗块。
   - **材质自适配着色描边（恢复头发/衣服/皮肤体积感）**：在 `DanbaidongLookMaps.EstimateOutlineColor()` 中自动采样各材质反照率 HSV 生成和谐着色描边——皮肤/面部为暖粉棕 `(0.56, 0.36, 0.36)`，银发为冷钢紫蓝，紫发为梅紫，奶白/格纹服装自动适配柔和灰米色描边（不再是死黑描边）；修复 `PBRToon/Stockings` 无 `_MainTex` 的告警（统一通过 `GetAlbedoTexture()` 读取 `_BaseMap`）。
   - **全角色同步刷新**：已重新生成 8 张 sRGB Ramp 并同步应用至 `Aegis_Lily`、`GFL2_Mishty`、`Firefly`、`StarTraveler`。

3. **建筑感展厅背景 + DanbaidongRP 官方 SkySystem SH 环境光 (`RenderReviewStage.cs`)**：
   - 告别纯黑虚空：将 `RenderReviewStage.cs` 的 `_camera.clearFlags` 切换为 `Skybox` 以呈现 DanbaidongRP `GradientSky`，并程序化构建 **双层圆台底座 + 金属装饰环 + 半圆建筑廊柱与背墙 + 顶部光束过梁**（对标 DanbaidongRP 示例的建筑光影展厅），为展厅墙壁添加柔和漫反射补光（棚拍灰蓝 / 日光暖白 / 逆光深蓝紫），让浅色头发与服装的着色描边清晰可读。
   - 保留 3/4 侧顶主光（`intensity = 2.20`）+ 阴影侧补光 + 纯背光轮廓光 + `GradientSky.exposure = -1.35 EV`（棚拍）/ `-0.85 EV`（日光）/ `-1.95 EV`（逆光）。

4. **少女前线 2 原生模型（米什缇 `Mishty`）验证导入**：
   - 零外部插件纯 Python PMX 2.0 → Humanoid FBX 转换脚本 [ArtSource/Blender/import_pmx_to_danbaidong.py](file:///E:/project/AnimeCS/ArtSource/Blender/import_pmx_to_danbaidong.py)（已同步修复 `eyeblend` 分类）。
   - `Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx`（72,023 顶点、Humanoid 骨骼、8 张原生法线、14 张原生 RMO → `PBRMask`、原生 `HairSpec`、蕾丝 AlphaClip），已注册至 `ContentCatalog.asset`（`_seatOutfits` 第 3 位，紧挨莉莉）。

5. **二次元 RPG 展示动画（已修复倒走）+ 防穿模二次物理升级**：
   - 已修正 `ArtSource/Blender/anime_showcase_motions.py` 中 `stride_y` 符号反转，重烘 `AnimeShowcaseMotions.fbx` 与 `Assets/Resources/AnimeShowcase.controller`（站立 / 跑动 / 下蹲 / 漫步 / 展示 5 动作）。
   - `HumanoidSecondaryMotion.cs` & `SecondaryMotion.asset` 已升级面部/颈部/前胸/双肩碰撞体（迭代 `6` 次、间隙 `0.024m`）。

---

## 二、高光/皮肤泛白问题的精确根因诊断（供 Codex 优先修复）

用户实机截图（流萤、莉莉）反馈：**整体服装与深色部分基本达标，但面部/皮肤以及原本偏白的浅色色块（白衣、浅发）叠加光照后仍明显发白发亮，缺乏参考图的柔润通透感。** 经核查 `PBRToonFace.shader`、`PBRToonBase.shader`、`DanbaidongTonemapping.hlsl`、`RenderReviewVolume.asset`、`RenderReviewStage.cs` 与贴图采样，确认由以下 5 个叠加效应共同导致：

1. **多路光照直接相加导致总辐照系数 `> 1.0`（白光堆叠）**：
   - `PBRToonFace.shader`（L421, 504–506, 567–569, 579, 600–601）与 `PBRToonBase.shader` 中：`最终色 = DirectDiffuse + DirectSpec(含NoseSpec) + PunctualFillDiffuse + IndirectDiffuse + IndirectSpec + RimLight`。
   - 当前 Studio 参数下，`_key.intensity = 2.20` 与 `_SelfLight = 1.90`（`Ember_Firefly` 甚至仍为 `2.05`）混合后 `dirLight.lightColor ≈ 2.13`，仅主光漫反射项 `2.13 / PI ≈ 0.678`，再加上点光源补光 `_fill`（`intensity = 1.15, baseContribution = 0.22`）、天空 SH 漫反射（`GradientSky.exposure = -1.35`, `_IndirDiffIntensity = 0.45`）、电介质高光 `F * DV + _NoseSpecColor` 与边缘光，**叠加总亮度增益接近 `1.05 ~ 1.25`**。
   - 此外注意：`PBRToonFace.shader` 第 361 行将 `directOcclusion` 硬编码为 `1`（CBUFFER 里的 `_DirectOcclusion` 仅在 `PBRToonBase.shader` L476 生效，对 `Face` 无效），因此降低 `_DirectOcclusion` 无法压低脸部主光亮度。
2. **高明度贴图碰上线性空间叠加与逐通道 ToneMapping 去饱和（浅色色块越照越白）**：
   - 实测贴图：`Lily_T01.png` 平均 RGB `(0.893, 0.770, 0.755)`（`maxLum = 0.960`）；`Firefly_T01.png` 平均 `(0.917, 0.865, 0.856)`（`maxLum = 1.000`）；`Lily_T03.png` 白裙 `maxLum = 0.976`。
   - 深色布料乘以 `1.15` 仍在合理区间，但浅肤色/白衣/浅发 Linear 本底已达 `0.78–1.00`，乘以 `>1.0` 的叠加光照后整体冲过 `1.0`，进入 `GranTurismoTonemap`（`Common.hlsl` L110–112 逐 R/G/B 通道独立压缩）：当 R 通道先触及 `shoulderStart` 向 `peak = 1.0` 压平时，G/B 通道仍在 `contrast = 1.08` 的线性段上升，导致**高光去饱和漂白**（暖桃肤色褪成白纸色、浅发与白衣褶皱被抹平）。
3. **`RenderReviewVolume.asset` 对比度与 Bloom 放大泛白**：
   - `Tonemapping`（`mode = 4`, `contrast = 1.08`, `linearSectionStart = 0.22`, `linearSectionLength = 0.42`）+ `ColorAdjustments`（`contrast = 2`）会抬高中高亮度；`Bloom`（`threshold = 1.18, preFilterScale = 2, intensity = 0.22`）会对超过阈值的白衣/发梢边缘做 `2x` 预滤波放大。
4. **`v6` `FaceRamp` 阴影底色过浅 + 脸部缺乏立体微阴影**：
   - `DanbaidongLookMaps.cs` 的 `FaceRamp` 目前 `deepShadow = (0.90, 0.80, 0.83)`、`_ShadowStrength = 0.78`，导致即便是背光半张脸明度也维持在 `~0.83` 以上，整张脸趋于扁平泛白。
5. **遗漏路径导致 `Ember_Firefly` 等角色未吃上最新预设**：
   - 实际目录为 `Assets/Content/Art/Characters/Ember_Firefly` 和 `Ember_StarTraveler`（不是 `Firefly` / `StarTraveler`），流萤目前仍残留旧版 `v4` 过亮参数（`_SelfLight = 2.05`, `_DirectRimWidth = 0.85`）。

---

## 三、可直接复制给 Codex 的下一步接续提示词

```text
请先阅读 Design/Handoff/CODEX_HANDOFF.md（重点看第二节“高光/皮肤泛白问题的精确根因诊断”）和 Design/DanbaidongRP_Portable_Pipeline.md，当前 git 分支为 codex/danbaidong-rp。

【本轮首要任务：先彻底解决“面部/皮肤及浅色服装头发叠光泛白”，达到蓝色星原式柔润通透质感，不要魔改 DanbaidongRP 核心 Shader】

请按以下具体方案逐项落地并截屏对比验证（同时兼顾 莉莉 / 米什缇 / 流萤）：
1. 压住白光堆叠与总曝光上限（目标：受光面部与白衣在 HDR Linear 中保持在 ~0.72~0.85，留出高光与红晕层次，不冲破 1.0）：
   - 在 Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs：
     * 降低主光与补光叠加总量：Studio _key.intensity 从 2.20 降到 ~1.45~1.55（Daylight ~1.70，Rim ~1.25）；
     * 将阴影侧 _fill 的 baseContribution 从 0.22 降到 0.08~0.10（或 _fill.intensity 降至 0.65），避免正面/侧面多光源漫反射反复相加冲白；
     * 适当回调 GradientSky.exposure（如 Studio -1.65 EV，Daylight -1.15 EV），让暗部靠天空 SH 保留通透色彩而非整体提白。
   - 在 Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs：
     * 降低材质 _SelfLight（从 1.90 降到 ~1.35~1.42），防止 _MainLightColorLerp 把方向光抬高；
     * 对 Face / Skin / 浅色高明度贴图增加柔和的 _BaseColor 轻微暖肉调压白保护（例如 Face/Skin 若贴图平均亮度 > 0.80，给一个温和防过曝系数 ~0.88~0.92 + 极淡桃色偏转 (0.94, 0.90, 0.88)，浅白布料/浅发最高控制在 ~0.88~0.92），让高光不再一照就成纯白块；
     * Face / Skin 进一步收敛诱发泛白的附加高光：_IndirSpecIntensity = 0.01~0.02、_Smoothness = 0.02、_NoseSpecColor.a 降至 0.08、_DirectRimFrontCol 强度降至 0.22~0.28；Face/Skin 的 _ShadowStrength 调回 ~0.85~0.90，配合柔润但不苍白的暖蜜桃 sRGB FaceRamp/SkinRamp（deepShadow 约 (0.83, 0.69, 0.72), sssBand 约 (0.94, 0.80, 0.77)）恢复面颊红晕与鼻下/颈部立体柔和暗部；
     * 注意在 PBRToonFace.shader 中 _DirectOcclusion 未参与计算（L361 为常量 1），请通过 _SelfLight、_BaseColor、_ShadowRampTex、_IndirDiffIntensity 与场景灯光强度来控制面部亮度，不要修改 DanbaidongRP Shader。
2. 调整后处理曲线避免逐通道压白（Assets/Settings/RenderReviewVolume.asset）：
   - GranTurismo Tonemapping 目前 contrast = 1.08 且 ColorAdjustments.contrast = 2 会把中高亮往白推：请把 Tonemapping.contrast 降到 ~0.95~1.00，linearSectionStart ~0.18，linearSectionLength ~0.48~0.55，ColorAdjustments.contrast 设为 0，Bloom.intensity 降至 ~0.12（preFilterScale 降至 1.0，threshold 提高到 1.35~1.50），保证只有真正的金属高光和自发光才会泛光，白衣和脸颊绝不溢白。
3. 补齐全部角色的预设刷新（修正之前漏掉目录名的问题）：
   - 对 Assets/Content/Art/Characters/ 下全部实际目录（Aegis_Lily、GFL2_Mishty、Ember_Firefly、Ember_StarTraveler 等）统一重新生成 Ramp 并重跑 DanbaidongMaterialPreset.Apply（注意保留 Mishty_Lash_04 眼睑叠加层的 DstColor / OneMinusSrcAlpha 透明混合与蕾丝 AlphaClip）。
   - 用 RenderReviewStage 在 Studio / Daylight 光照下分别截取 莉莉、流萤、米什缇 对比图并用 read_file 肉眼确认面部肤色柔和有层次、白衣与浅发褶皱分明。

【完成泛白修复后，再继续推进展示体验与动画物理】
4. 运行 EditMode 测试、PlayMode (RenderReviewTests) 与 Windows 64 位增量打包（Builds/Windows/AnimeCS.exe），确保 0 报错且打包生效。
5. 展示体验与实时调参面板：保留 FPS 代码不删除，可在大厅一键直达或默认进入 Render Review，并在面板增加主光角度（水平/俯仰）、描边粗细、边缘光强度、Bloom/曝光实时滑块。
6. 动画与防穿模精修：为 AnimeShowcase.controller 引入更自然的二次元 RPG 待机/眨眼/走跑动画，并在实机「漫步」「跑动」「转身」下微调 HumanoidSecondaryMotion.cs 防穿模参数。
7. 每次完成阶段后把最新改动与验证结果追加到 Design/Handoff/CODEX_HANDOFF.md。
```

## 四、2026-11-28 实机复查与分阶段校准

### 灯光、材质与取证

- 在 Unity 6000.5.5f1 的 Render Review 固定特写机位采集三位角色的棚拍、日光基线。每个视图同时保存带后处理的 960×720 PNG 与关闭后处理的 RGBAHalf 线性读回。基线测试通过，机器当次使用 D3D11。
- 首轮把主光设为棚拍 1.50、日光 1.70、逆光 1.25，补光漫反射贡献设为 0.09，天空曝光改为 −1.65 / −1.15 / −1.95 EV。GT 对比 0.98、线性段 0.18 / 0.52，调色对比 0，Bloom 阈值 1.42、预滤波 1、强度 0.12。
- 以 Characters 实际路径枚举 12 个角色目录，重建共享 Ramp 并应用至 123 个角色材质。米什缇眼睑保留 DstColor / OneMinusSrcAlpha、透明队列与关闭深度写入，保留五个已裁切的蕾丝材质。其余八个旧模型缺少 Face SDF，以 Skin Ramp 与网格法线着色。共享刘海阴影仍使用专用材质。
- 首轮读回发现莉莉日光面颊红通道仍到 1.04，流萤白衣接缝有局部尖峰。进一步按图集浅色采样占比设定保护色，缩窄浅布描边附近的轮廓光。脸部着色器的边缘光颜色 alpha 控制主光颜色混合，实际强度还需调整 RGB。
- 编辑器切入 Play Mode 时发现 GGX 天空反射采样纹理在同帧重新创建管线时引用了已延迟销毁的资源。清理后立即置空引用，重新运行基线和两轮对照采集均通过。变更位于 C# 资源生命周期，核心 Shader 无改动。

### 展示、动画与物理

- 保留登录页与大厅一键进入渲染查看。右侧可展开“实时调参”，控制主光水平与俯仰偏移、描边倍率、边缘光、Bloom 及曝光 EV。材质调节通过子网格属性块生效，后处理使用独立 VolumeProfile 实例。
- Blender 重新烘焙了 3.6 秒呼吸待机、36 帧漫步和 24 帧跑步。调整足部俯仰连续性、骨盆上下运动、重心横移及手腕跟随。展示控制器采用独立眼睑层。莉莉、流萤、米什缇在导入阶段生成闭眼形态，实测三套绑定均能达到闭眼权重 90 以上。
- 三人各采集漫步、跑动、转身、闭眼共 12 帧。调整胸前、面部与上臂碰撞余量，检查米什缇骨架时另发现自动 Humanoid 把一根发链映射成 Jaw，已清掉该可选映射。
- 全量 EditMode 历史基线为 147 项，通过 136、失败 11。失败来自对战八人名册、米什缇缺少第一人称配套等。用户随后明确本轮仅验证渲染、材质、物理与展示动画，保留现有对战名册，不再运行 FPS 对战测试。

### 最终线性亮度读回

[棚拍、日光前后对照](RenderReview-Lighting.jpg) · [漫步、跑动、转身与闭眼](RenderReview-Motion.jpg)。原始 PNG 和线性 RGBAHalf 存于本机 Builds/RenderChecks/Review20261128 的 before、after 子目录。以下数据取自 960×720 特写，图像坐标从左上角计。亮度 Y = 0.2126R + 0.7152G + 0.0722B，P95 取固定面颊矩形的第 95 百分位；峰值为该区域所有像素三个通道的最大值。

| 角色与面颊区域（起点含，终点不含） | 棚拍 Y P95 前 → 后 | 日光 Y P95 前 → 后 | 修复后最高通道，棚拍 / 日光 |
| --- | --- | --- | --- |
| 流萤 (482,280)–(548,317) | 0.941 → 0.728 | 0.992 → 0.767 | 0.851 / 0.901 |
| 莉莉 (493,280)–(546,317) | 1.062 → 0.782 | 1.130 → 0.820 | 0.924 / 0.975 |
| 米什缇 (488,282)–(545,311) | 0.821 → 0.738 | 0.879 → 0.781 | 0.872 / 0.922 |

流萤白衣接缝 (405,532)–(472,607) 在日光下的 Y P95 从 1.221 降至 0.753，最高通道从 2.764 降至 0.809。棚拍下这块布料处于阴影，修复后 Y P95 为 0.525。米什缇源脸图带有较浓的琥珀色，因此单独平衡脸与身体材质的绿、蓝通道，使暗部保持暖色并留出红通道余量。以上测量适用于默认预设和记录机位，实时曝光滑块允许主动超出此范围。

---

## 五、2026-11-28 v7 鸣潮级面部柔和过渡、物理防高频抖动与自然 RPG 动作升级

1. **面部光影从“块状分割”升级为“鸣潮式丝绒通透过渡”**：
   - 根因：`DanbaidongCoreShaderHelpers.hlsl` 中 `SigmoidSharp(x, center, _ShadowSmoothNdotL * 5)` 使用 `100000^(-3 * sharp * (x-center))`，原先面部 `_ShadowSmoothNdotL = 0.48`（陡度 `k ≈ 83`）导致明暗交界压缩在 `< 3.5%` 脸宽内，在侧光/逆光下把脸生硬切成“一半白一半暗”。
   - 修复（不改核心 Shader）：
     * [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs)：将 `Face` 的 `_ShadowSmoothNdotL` 降至 `0.10`（`Skin` 降至 `0.14`），`_ShadowStrength` 调整为 `0.72`（`Skin = 0.76`），`_FaceFormWeight` 由 `0.10` 提升至 `0.30`（让 3D 脸颊/鼻梁曲率自然融合进 SDF），`_FringeShadowWeight` 柔化至 `0.36`，`_ShadowOffset` 调整为 `0.42`。
     * [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs)：重做 `FaceRamp` 与 `SkinRamp` 宽桃粉 SSS 过渡带（`deep = (0.88, 0.77, 0.79)`, `mid = (0.94, 0.83, 0.83)`, `sss = (0.98, 0.87, 0.84)`, `tMid = 0.28..tSss = 0.72`）。
     * [RenderReviewStage.cs](file:///E:/project/AnimeCS/Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs)：逆光预设主光偏角由 `76°` 微调至 `88°` 并轻微提亮展厅墙壁氛围补光，消除逆光黑背景与阴阳脸硬切。
     * 已通过 `CharacterShading.RebuildDanbaidongCast` 同步重建全部 123 个角色材质。

2. **彻底修复头发与服装物理的“高频抽搐”与穿模回弹**：
   - 根因诊断：[SecondaryMotionSolver.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/SecondaryMotionSolver.cs) 原存在 4 个引发 60–120Hz 高频震荡的问题：① `stiffness = 340..420` 强拉回静止姿态 + 碰撞推出系数 `1.2x` 过冲回弹；② 多个重叠碰撞体（前胸/肩球/上臂）只取单一最大穿透导致两两乒乓互踢；③ 静态原姿态已贴近身体的发丝/裙摆在待机时持续与碰撞体对抗；④ 极短辅助骨（`< 1.2cm`）放大微米偏移成大幅旋转抽搐。
   - 修复：
     * [SecondaryMotionSolver.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/SecondaryMotionSolver.cs)：新增 `CalibrateRestPose()` 为每对 `(joint, contact)` 自动标定初始安全间距消除待机对抗；锁定 `< 1.2cm` 退化短骨；改为**多碰撞体联合柔和推出**（阻尼系数 `0.85x`，无过冲、无乒乓）；碰撞接触时仅消除法向内冲速度保留切向平滑贴身滑动（仿原神/鸣潮丝滑贴肤）；渲染态增加低通平滑与微死区过滤；裙摆邻居耦合降至 `0.16`。
     * [SecondaryMotion.asset](file:///E:/project/AnimeCS/Assets/Content/Data/SecondaryMotion.asset)：全面调柔为临界阻尼垂坠质感（`hair stiffness = 155 / damping = 0.30`，`skirt = 205 / 0.38`，`gravity = -1.35`）。
   - 验证：`HumanoidSecondaryMotionTests` 全部 **3/3 通过**（覆盖全 9 位角色碰撞体绑定、60Hz/30Hz 响应、传送重置、非均匀缩放与急转角限速）。

3. **二次元 RPG 待机/漫步/跑动动画与自然眨眼微表情升级**：
   - [anime_showcase_motions.py](file:///E:/project/AnimeCS/ArtSource/Blender/anime_showcase_motions.py)：将 `AnimeIdle` 升级为 **6.0 秒（180 帧）活体待机**（含 2 轮胸腔呼吸、错相肩肘手腕柔波随动、自然左右微张望与重心微摆、柔美二次元手势）；优化 `AnimeWalk` 骨盆 8 字重心与足跟-足尖滚动及手腕延迟跟随；重烘 [AnimeShowcaseMotions.fbx](file:///E:/project/AnimeCS/Assets/Content/Art/Characters/AnimeShowcaseMotions.fbx)。
   - [AnimeShowcaseBake.cs](file:///E:/project/AnimeCS/Assets/Editor/AnimeShowcaseBake.cs)：眨眼曲线升级为真实非对称快闭慢睁 + 周期双眨眼（同时自动补导缺失 `ShowcaseBlink` 的 FBX），重建 [AnimeShowcase.controller](file:///E:/project/AnimeCS/Assets/Resources/AnimeShowcase.controller)。
   - 验证：`RenderReviewCaptureTests.CaptureReferenceLighting` 通过（含棚拍/日光/逆光/漫步/跑动/转身/眨眼全量抓图，三位角色眨眼权重均 `> 90`）。

### 下一步建议
- 可在 Unity Editor 中直接执行一次 Windows 64 位增量出包（`Builds/Windows/AnimeCS.exe`），把 v7 柔和面部光影、防抖动物理与 6 秒自然待机打进最新可执行包实机体验。
- 如后续继续导入新的鸣潮/少前2/MMD 角色，直接运行 `ArtSource/Blender/import_pmx_to_danbaidong.py`（或 `danbaidong_character_prep.py`）+ 菜单 `AnimeCS/美术/重建 DanbaidongRP 角色材质与贴图` 即可一键套用整套 v7 质感与防抖物理。

---

## 六、2026-11-28 v8 白丝/黑丝材质细分与 KawaiiPhysics 式防穿模柔顺物理重构

1. **`unity-engineering` 技能入库**：
   - 已将 `E:\.codex\skills\unity-engineering` 完整保存至 Antigravity 全局技能目录 `C:\Users\asus\.gemini\antigravity\skills\unity-engineering`，后续所有 Unity 工程开发统一遵循其零帧分配、职责分离、明确验证标准。

2. **白丝 / 黑丝 / 亚光布料 / 缎面皮革 / 金属材质精细区分**：
   - 根因：`PBRToonStockings.shader` 的 `lerp(_StockingsColorOutside, _StockingsColorInside, pow(NdotV, _StockingsPow))` 此前对莉莉白丝错误使用了暗紫边缘色 `(0.72, 0.65, 0.86)`、`StockingsRamp` 深灰紫暗部及 `_Smoothness = 0.42`，导致白丝呈灰暗塑料管质感。
   - 修复：
     * [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs)：新增 `DanbaidongSurfaceRole.WhiteStockings`、专用柔光 `WhiteStockingsRamp.png`（暖粉紫柔暗部 + `0.010` 极微丝绒光）以及亚光白丝 `PBRMask`（`smoothness = 0.08..0.15`）。
     * [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs)：按贴图平均明度（`> 0.58`）**自动区分白丝与黑丝**——白丝采用反向珍珠白菲涅尔（中心透暖粉肉色 `1.06/0.95/0.93`、边缘纤维叠厚泛雪白 `1.22/1.22/1.26`、低粗糙度亚光 `_Smoothness = 0.14` / `_IndirSpecIntensity = 0.04`），黑丝保留中心透肤、边缘收深丝光；同步拉开布料（`0.26`）、皮革（`0.38`）、金属（`0.85`）反射层级。
     * [CharacterShading.cs](file:///E:/project/AnimeCS/Assets/Editor/CharacterShading.cs)：为 `Lily_Stockings` 绑定 `WhiteStockings` 与轻提亮 `_BaseColor (1.10, 1.08, 1.06)`，并在重建时自动重生成丝袜 `PBRMask`。

3. **借鉴 KawaiiPhysics / MagicaCloth2 / VRM SpringBone 的防穿模平滑发束与布料物理**：
   - [SecondaryMotionSolver.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/SecondaryMotionSolver.cs)：新增零每帧分配的骨骼挂载平面限位器 `PlaneContact`（KawaiiPhysics PlanarLimit）、KawaiiPhysics 风格世界空间惯性阻尼（`0.72x`）与更柔顺的渲染态低通平滑。
   - [HumanoidSecondaryMotion.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs)：
     * 基于 Head 局部空间几何位置自动划分 `FrontBang`（前刘海）/ `SideLock`（鬓角）/ `BackHair`（后发/长辫/头纱），为前刘海挂载 Head 平面屏障彻底杜绝向后穿进眼睛/脸颊，为后发与披风挂载 Chest 背部平面防止转身穿胸；
     * 实现根-梢刚度与阻尼梯度曲线（根部稳固、末端叶骨加重阻尼 `+0.14` 与收紧独立摆幅 `0.68x`），彻底消除发梢细碎抽搐；
     * 新增 `BindHairNeighbors()` 将相邻平行发束温柔耦合为整体丝滑轮廓；
     * 加粗上臂胶囊（`0.15 -> 0.22`）并新增左右三角肌/肩峰胶囊 `LeftDeltoid / RightDeltoid`，彻底解决露肩袖边与绿链条穿插上臂的问题。
   - 验证：重建全量角色材质通过，`HumanoidSecondaryMotionTests`（3/3）+ `RenderReviewCaptureTests`（1/1）全部 **4/4 通过**。

### 下一步建议
- 可在 Unity Editor 中执行一次 Windows 64 位增量打包（`Builds/Windows/AnimeCS.exe`），在实机中查看 v8 白丝质感与平滑防穿模物理。
- 后续细节打磨：检查米什缇脚踝处一根 PMX 细飘带骨在快速转身时的权重/惯性，以及持续收集或制作更多鸣潮/原神级高质量 RPG 动作片段（如受击、冲刺起跑/急停、多段待机表演）。

---

## 七、2026-11-28 v9 二次元皮肤“肉感”SSS、男漂泊者全管线预处理、米什缇发丝高光修复与手部解剖动作升级

1. **皮肤“肉感”与发丝/丝袜材质精细化（未改核心 Shader，纯贴图/预设/模型预处理解决）**：
   - [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs)：
     * 重做 `FaceRamp` 与 `SkinRamp` 暖珊瑚桃粉血色 SSS 过渡带（`SkinRamp` 含微弱丝绒漫反射光泽 `0.016`，消除硬塑料与死灰泥质感）；
     * 在 `GetOrCreatePBRMask()` 中为原生 UE/GFL2 `*_RMO.png` 增加皮肤/白丝清洗逻辑（`Metallic = 0`、`Smoothness <= 0.18`），保留锁骨与指缝 AO 的同时彻底杜绝米什缇皮肤出现油亮塑料感；
     * 升级 512×512 `AnimeHairSpec.png` 为更纤细的多频丝绸发丝天使环，并新增 `EstimateHairSpecColor()` 按发色明度自适配高光（黑发冷银柔光、浅紫发丁香丝光）；
     * 柔化皮肤描边色 `(0.48, 0.37, 0.37)` 与线宽 (`0.48`)，白丝 `WhiteStockingsRamp` 增强阴影边缘暖肉透肤感。
   - [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs)：
     * 修复 **米什缇发顶扁平灰横条** 根因：新增 `PreferCylindricalHairSpec`，对经 Blender 柱面 UV1 投影的头发强制使用柱面 `AnimeHairSpec.png`（不再拿 UV0 布局的原生 `Mishty_Hair_17_HairSpec.png` 错位采样）；
     * 调优 `Skin` 曲率阴影包裹（`_ShadowOffset = 0.44`、`_ShadowSmoothNdotL = 0.11`、`_ShadowStrength = 0.84`、`_Smoothness = 0.11`、`_IndirSpecIntensity = 0.055`）与柔和暖桃边缘光，显著提升四肢/锁骨/手指体积肉感。

2. **补齐男漂泊者 (`Aegis_Rover`) 完整 DanbaidongRP 预处理 & 流萤皮肤/白袜拆分**：
   - [danbaidong_character_prep.py](file:///E:/project/AnimeCS/ArtSource/Blender/danbaidong_character_prep.py)：
     * 新增 `rover` 与 `firefly` 预处理配置，支持自动保留嵌入动画并规范化剥离重复 `Skeleton|` 前缀（保留 `Rover.fbx` 全部 19 组原生动画与 `Firefly.fbx` 全部 BlendShape）；
     * 为 **男漂泊者** 拆分 `Rover_Lash`（995 面）与 `Rover_Skin`（258 面：裸露右前臂与脖颈），应用强柔化脸部球形法线（`0.42`，彻底消除下颌线多边形硬切阴影）、柱面头发 UV1、顶点色光滑描边，并生成 `RoverFaceSDF.png` 与 `RoverFace.txt`；
     * 为 **流萤** 从 `Firefly_T00` 拆分 `Firefly_Skin`（3,672 面：双手、全部手指/指甲、脖颈、大腿）与 `Firefly_Stockings`（1,254 面：过膝白袜），彻底解决此前手部呈灰塑料假手的问题。
   - [CharacterShading.cs](file:///E:/project/AnimeCS/Assets/Editor/CharacterShading.cs)、[CastArtImport.cs](file:///E:/project/AnimeCS/Assets/Editor/CastArtImport.cs)、[DanbaidongCharacterSetupTool.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongCharacterSetupTool.cs)、[CharacterFringeBake.cs](file:///E:/project/AnimeCS/Assets/Editor/CharacterFringeBake.cs)、[CharacterOutlineImport.cs](file:///E:/project/AnimeCS/Assets/Editor/CharacterOutlineImport.cs)、[ShowcaseEyelids.cs](file:///E:/project/AnimeCS/Assets/Editor/ShowcaseEyelids.cs)、[AnimeShowcaseBake.cs](file:///E:/project/AnimeCS/Assets/Editor/AnimeShowcaseBake.cs)：
     * 为男漂泊者补齐 `Rover_T01 -> Eye`、`Rover_Lash -> Lash`、`Rover_Skin -> Skin`、`RoverFringe.asset` 刘海投影与 `ShowcaseBlink` 闭眼动画绑定。

3. **边缘物理微调 + 解剖学自然手部动作升级**：
   - [HumanoidSecondaryMotion.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs)：加粗小腿胶囊间隙并针对膝下/脚踝小飘带与鞋带链应用高刚度低摆幅阻尼（`swing <= 4.5°`, `inertia *= 0.22`），进一步收紧鬓角与叶骨摆幅。
   - [anime_showcase_motions.py](file:///E:/project/AnimeCS/ArtSource/Blender/anime_showcase_motions.py)：修正手指弯曲轴从世界 `+X` 改为**手部局部掌心屈曲轴**（`hand_rot @ (0, ±1, 0)`）并引入自然指序递增弯度（食指轻展、无名指小指柔卷，跑步握拳自然收拢），重烘 `AnimeShowcaseMotions.fbx` 与 `AnimeShowcase.controller`。

4. **通用入库 SOP 沉淀 & 全量验证**：
   - 已将完整的新模型逐项后处理规范写入 [DanbaidongRP_Portable_Pipeline.md](file:///E:/project/AnimeCS/Design/DanbaidongRP_Portable_Pipeline.md) 第三节，便于后续新项目导入任意模型直接复用。
   - [RenderReviewCaptureTests.cs](file:///E:/project/AnimeCS/Assets/Tests/PlayMode/RenderReviewCaptureTests.cs) 扩展纳入 `rover`（全 4 角色 × 棚拍/日光/逆光/漫步/跑动/转身/眨眼共 28 帧实机取证），`HumanoidSecondaryMotionTests`（3/3）+ `RenderReviewCaptureTests`（1/1）全部 **4/4 通过**。

---

## 八、2026-11-28 v10 灵活受光变宽描边、丝绒天使环、3D 面部立体感与跑动裙摆防穿模精修

1. **启用 DanbaidongRP 受光消隐灵活描边 + 曲率/高度/开放边变宽顶点色（对标官方 Suomi 样例）**：
   - 根因定位：`CharacterOutline.shader` 中 `directThreshold = saturate(0.8 - _OutlineDirectLightingOffset)`，此前 `_OutlineDirectLightingOffset = -0.20` 导致阈值锁死在 `1.0` 从而完全关闭了受光侧描边消隐；且 `_OutlineColor.a = 0.90` 覆盖了本地贴图色彩，叠加平坦顶点色 Alpha 造成全边缘均等线框感。
   - 修复：
     * [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs)：将 `_OutlineDirectLightingOffset` 校准为 `0.58`（脸/皮肤）/ `0.48`（发/布）并配暖调受光增亮色，使亮面轮廓自然融光变淡、暗面轮廓保持利落立体；
     * [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs)：`EstimateOutlineColor()` 将 `_OutlineColor.a` 调至 `0.54–0.72`，让描边自然吸入各区域局部贴图原色；
     * [danbaidong_character_prep.py](file:///E:/project/AnimeCS/ArtSource/Blender/danbaidong_character_prep.py)：升级顶点色 Alpha 烘焙——脸部五官内部柔滑过渡至下颌线/耳缘（`0 -> 0.58`），发顶圆顶轻细（`0.44x`）而发梢/下摆利落（`1.0x`），布料单层开放边（如百褶裙底边）自动收细至 `0.32x` 消除纸片黑边。

2. **柔和丝绸天使环 + 遗留未预处理模型发丝高光兜底**：
   - [DanbaidongLookMaps.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs)：重绘 `AnimeHairSpec.png` 为宽柔和羽化天使环并在 `v > 0.72` 发旋区域完全淡出，彻底消除俯视发旋放射状白条；
   - [danbaidong_character_prep.py](file:///E:/project/AnimeCS/ArtSource/Blender/danbaidong_character_prep.py)：将头发柱面 UV1 中心略下移至 `eye_z + 0.046`，让莉莉头纱下方的发丝天使环清晰自然；
   - [DanbaidongMaterialPreset.cs](file:///E:/project/AnimeCS/Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs)：对尚未经过 Blender 柱面 UV1 预处理的遗留角色（如莫宁）自动压柔 `_SpecColor (0.28x)` 与 `_AnisotropicSlide (0.04)`，消除 UV0 错位碎块高光。

3. **3D 手办级面部立体感增强（保持零硬色块、零塑料感）**：
   - 修复 `FaceSDF.png` G/B 通道此前峰值 `0.55` 导致 `PBRToonFace` 鼻尖微高光 `step(1 - faceSpecStep, b)` 恒为 0 的问题（提升至 `0.88` 并增强鼻梁/颧骨/眼眶柔和地形过渡）；
   - 保持 `_ShadowSmoothNdotL = 0.11` 丝绒过渡不变，温和提升 `_FaceFormWeight = 0.46`、`_FringeShadowWeight = 0.50`、`_NoseSpecColor.a = 0.16` 与 `FaceRamp` 立体明暗跨度，同时适度收敛环境漫反射填充（`0.34–0.38`），让男漂泊者/莉莉/米什缇面部拥有真实的立体体积感与刘海层次。

4. **彻底修复莉莉跑动时大腿穿透前裙摆**：
   - [SecondaryMotionSolver.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/SecondaryMotionSolver.cs) & [HumanoidSecondaryMotion.cs](file:///E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs)：为腰臀裙摆链标记 `IsSkirt`（提高静止碰撞体余量下限至 `0.78`、加厚大腿前侧碰撞胶囊、并在主动碰撞推出时给予最高 `54°` 避让余量，同时保持自由惯性摆动沉稳且所有发束单步转角仍严格受限），已通过 `HumanoidSecondaryMotionTests`（3/3）+ `RenderReviewCaptureTests`（1/1）全部 **4/4 验证**。

---

## v15 — DX12 默认开光追/切角防闪烁 + 莉莉头巾凝滞角修复 + 索米 5 角色展示阵容接入

### 1. 改动文件
- `Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs` & `Packages/com.unity.render-pipelines.danbaidong/Runtime/ScreenSpaceLighting/ScreenSpaceDirectionalShadowsPass.cs` — 修复 `Select()` 中 `PerObjectShadowProjector.CollectRenderers()` 在角色未激活时调用导致漏收集的问题；新增零 GC 的 2 帧 DXR 重武装机制（进入、切角、缩放时自动清空 RTAS 并稳定蒙皮 2 帧再恢复 DXR），并在光追开关切换时主动释放并以 RenderGraph `clearOnFirstUse` 清空 `RaytracedShadow` / `RaytracedShadowMoments` 双缓冲历史。
- `ArtSource/Blender/danbaidong_character_prep.py` & `Assets/Content/Art/Characters/Aegis_Lily/Lily.fbx` — 实测定位莉莉护士头巾（`Lily_T07`）最低尖角（`z=1.286m`）受 `SpringHair_Head_02_1` 驱动，原骨端低于实际布料下摆约 `20cm` 导致下摆尖角僵硬凝滞；已将骨端回收到真实下摆位置（零拓扑/UV/权重破坏）。
- `ArtSource/Blender/import_pmx_to_danbaidong.py`, `Assets/Content/Art/Characters/GFL2_Suomi/`, `Assets/Editor/*`, `Assets/Tests/PlayMode/*` — `find_matching_map()` 补齐 `Textures/normalmap/` 扫描以导入少前2 索米全部 6 张原生法线/RMO 贴图，剥离 `Emotions1/2`，保留 656 顶点原生 `ShowcaseBlink` 眨眼、透明叠乘眼影、哑光毛绒 `Fur`、奶油白丝与香槟金发天使环，完整接入 5 角色展示名册（`Rover`, `Lily`, `LilyMain`, `Mishty`, `Suomi`）。

### 2. 定向验证
- **Unity 5 角色重建**（`LilyMainCatalogSetup.RebuildFiveCharacterRoster`, `-force-d3d11`）：`EXIT=0`。
- **D3D11 PlayMode**（`HumanoidSecondaryMotionTests` + `RenderReviewTests` + `CaptureReferenceLighting`）：全部通过，并目视验收索米棚拍/日光/走跑/眨眼/俯视天使环及莉莉侧后方头巾动态。
- **DX12 PlayMode**（`VerifyDx12RayTracingStability`, `-force-d3d12`, RTX 5070）：**1/1 通过**（非暂停默认开启与连续切角 `LilyMain -> Lily -> Suomi` 均无需手动开关光追，`worstFrameLumJump` `0.00008–0.00029`，`2146×1341 @ 1.25×` `msRtOn=4.89ms` vs `msRtOff=4.88ms`）。

---

## v16 / v16b / v16c — 默认参数 + DX12 GUI 防闪烁与眼周修复 + 索米官方飞书对齐 + 柔和展厅 + 三端部署/R2 + 空间清理

### 1. 改动文件
- `Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs`, `RenderReviewScreen.cs`, `Assets/Settings/RenderReviewVolume.asset`, `Assets/Scripts/Presentation/Match/LocalGame.RenderReview.cs` — 默认描边倍率 `0.20`、Bloom 阈值 `0.75`、Bloom 强度 `0.52`；进入 RenderReview 时隔离主相机 `volumeLayerMask = 0`（阻断主相机与 Editor SceneView 抢占 DXR）；重武装倒计时改由展示相机真实 `RenderPipelineManager.endCameraRendering` 推进 4 帧；舞台升级为参考《白区卫星城4》低饱和灰白/暖石调性的明亮柔和展示厅（未导入原 1.36GB 地图）。
- `Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToonFace.shader`, `RaytracingShaderPassVisibility.hlsl`, `CharacterEyelashOutter.shader` — `VisibilityDXR` 跳过 `FLAG_EYELASH` 硬阴影遮挡；`CharacterEyelashOutter` 豁免刘海屏幕阴影变灰并为面部分离睫毛增加 `_LASH_INK_MASK` 仅透墨线裁切，彻底消除开光追时漂泊者/莉莉眼周灰黑多边形块。
- `ArtSource/Blender/import_pmx_to_danbaidong.py`, `Assets/Content/Art/Characters/GFL2_Suomi/Suomi_Transparent_{EyesPlus,EyeShadow}.png`, `Assets/Editor/CharacterShading.cs`, `DanbaidongMaterialPreset.cs`, `DanbaidongLookMaps.cs` — 对标 DanbaidongRP 官方飞书文档：索米眼部启用视差（`0.143 / 0.8 / 0.2`）与官方 `DanbaidongRP/PBRToon/EyeBlend`（黑底 `One/One` 高光 + 白底 `DstColor/Zero` 柔影）、丝袜 `_StockingsPow=2.2` 与原生法线/RMO、服装/金属/毛绒原生 RMO 与边缘光、金发官方 `HairSpec`（`0.11 / 0.01 / 3 / 0.10`）。
- `Servers/{Battle,deploy,AssetR2}/`, `Servers/README.md`, `.gitignore` — 整理 Data / Battle / AssetR2 三端一键 VPS 部署脚本 `Servers/deploy/deploy-vps.sh` 与零依赖纯 Python R2 上传工具 `Servers/AssetR2/upload_models_r2.py`（5 角色去重 `258.95 MB / 10 GB`，仓库零明文密钥）。

### 2. 定向验证与清理
- 已删除 `E:\project\.animecs-{battle-build,battle-check,character-kit-check}-*` 三个遗留克隆目录，E 盘净释放 **22.33 GB**（剩余 **185.34 GB**）。
- `RebuildDanbaidongCast`：`EXIT=0`；D3D11 PlayMode（`RenderReviewTests` + `CaptureReferenceLighting`）：**2/2 通过**；DX12 PlayMode（`VerifyDx12RayTracingStability`）：**1/1 通过**（默认开启与连续切角 `worstFrameLumJump 0.00004–0.00044`，`minOrbitLum=0.7896`，目视验收索米与漂泊者/莉莉光追眼部特写）。
- `bash -n Servers/deploy/deploy-vps.sh` & `Servers/Battle/run-battle.sh`：**2/2 通过**；`upload_models_r2.py --dry-run`：**通过**；仓库密钥扫描 `SECRET_CHECK_CLEAN`。

---

## v17 — 防穿模关键帧动画/IK/背包碰撞 + 全对局渲染管线同步与 3v2 阵营 + R2 实传上线 + 最终单份 Windows Release

### 1. 改动与交付
- **防穿模动画、骨骼与碰撞**：[anime_showcase_motions.py](file:///e:/project/AnimeCS/ArtSource/Blender/anime_showcase_motions.py)、[AnimeShowcaseMotions.fbx](file:///e:/project/AnimeCS/Assets/Content/Art/Characters/AnimeShowcaseMotions.fbx)、[danbaidong_character_prep.py](file:///e:/project/AnimeCS/ArtSource/Blender/danbaidong_character_prep.py)、[Suomi.fbx](file:///e:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Suomi/Suomi.fbx)、[HumanoidSecondaryMotion.cs](file:///e:/project/AnimeCS/Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs) — 重烘 7 段动画（实测最小双踝横距 `11.40 cm`、最大踝横滚 `0.01°`、最小腕髋横距 `23.22 cm`、最小肩外展 `19.87°`）；索米肩部天线外倾 `12°`（231 头姿 0 穿插，保留 656 顶点眨眼）并新增后背战术包防长发碰撞体。
- **全游戏对局渲染管线与 3v2 阵营**：对局与靶场全面接入 DanbaidongRP 展示调色、`0.20` 描边、眨眼及 DXR 4 帧重武装；阵营调整为 3 攻（`Rover`、`Mishty`、`Suomi`）/ 2 守（`Lily`、`LilyMain`）。
- **三端部署与 Cloudflare R2 实传**：`.gitignore` 加入 `id_vps_mcp`；`Servers/HotUpdate/Program.cs` 支持 `ANIMECS_R2_PUBLIC_URL` 302 跳转；`Servers/deploy/deploy-vps.sh` 支持 `--from-github` 稀疏拉取；新增 `Servers/deploy/deploy-from-windows.ps1`；`Servers/AssetR2/upload_models_r2.py` 升级 Windows TLS 证书自动定位与 8 线程并发并**已完成 5 角色（233 blob / `258.41 MB / 10 GB`）实传至 Cloudflare R2**（`updateManifestSha256=a1cc36e5deb31bb9a1dcbcc5133786f22b5d97c6449d873faf88a93d1f445bfd`）。
- **磁盘清理与唯一最终 Windows Release**：释放 C 盘旧 VS/SDK 残留 `8.64 GB`（C 盘剩余 `12.67 GB`）与 `Builds\` 根重复旧包 `1.50 GB`；零报错打出最终单份 `Builds\Windows\AnimeCS.exe`（`1,848,245,799 bytes`, `0 errors`）。

### 2. 定向验证
- D3D11 PlayMode（`HumanoidSecondaryMotionTests` + `RenderReviewTests` + `CaptureReferenceLighting`）：**6/6 通过**。
- DX12 PlayMode（`VerifyDx12RayTracingStability`）：**1/1 通过**（`worstFrameLumJump 0.00004–0.00019`，`msRtOn=3.99ms` vs `msRtOff=4.12ms`）。
- `DesktopClientBuild.BuildWindows`：`EXIT=0`（0 errors）；R2 233/233 blob + manifest 上传成功。
