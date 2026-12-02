# 渲染查看室 RenderReview vs 实际游戏局内（靶场 AimPractice + DustII）
## v23 全链路逐项实测对比报告

**不是同一套实际照明。查看室的相机同时吃到了自己 1.52 的 Key 和仍启用的大厅 1.75 的 Daylight。两张实战地图都只有一盏太阳。** 只关查看室的大厅方向光，Rover 脸从 `(242, 207.7, 188.9)` 降到 `(197, 166.2, 157.4)`，Lily 从约 `(241, 220.8, 208.8)` 降到 `(195.7, 179.3, 171.7)`。去掉查看室的两盏点光，脸中央几乎不变。Rover 另有一条独立的脸颈接缝成因，逆光时脸的 SDF 阴影与脸、颈不一致的间接光遮蔽叠加。v22 的脸光槽位绑定修复在本次实机中已生效。

**采样口径**　Unity `6000.5.5f1`、D3D12、RTX 5070 Laptop、PC、Linear。通过在线 Unity MCP 从正常入口进入查看室、开放靶场 `map.practice` 和 DustII 本地 BotMatch `map.dust2`。默认环境快照在各自真实角色相机的 `endCameraRendering` 内读取，避免把大厅相机或 Scene View 的 Volume 栈误认成角色相机的。受控像素用原相机和原渲染器的 `SingleCameraRequest`，仅临时改取景/灯光或运行时 MPB/Volume，实际渲染到 544×544 sRGB RT。A/B 同组保持同帧骨骼姿势，读取相同 UV，恢复基线再读一次。局内 Rover 使用游戏自身第三人称的全身网格，未拿裁掉头的第一人称替身当脸；Lily 使用靶位或局内 bot。

[逐 Renderer、每槽材质和完整 MPB 键值](Renderer-Slots-v23.md) · [现场快照及 A/B 索引](evidence/Index.md)

## 1. 三环境逐项实测对照

| 检查项 | RenderReview（默认棚拍） | AimPractice（PracticeHall） | DustII（BotMatch） |
|---|---|---|---|
| 场景和相机 | 独立运行时 `Render Review`，`Render Review Camera`，角色层 31 / Volume mask `0x80000000` | 实际地图加法场景，`Player Camera`，正常可见角色层 29 / Volume mask `0x1` | 实际地图加法场景，`Player Camera`，正常可见角色层 29 / Volume mask `0x1` |
| Renderer / AA / HDR | `UniversalRenderer`，SMAA High，HDR on，MSAA 实效 1，RP renderScale 1.25 | 同左 | 同左 |
| 最终目标和采样 | 原生 `1394×770 R8G8B8A8_SRGB` RT，UI 设置 2×；近/远 `0.045/35`、FOV 34°（观测快照） | 默认 `910×512` Game View，非 RT；近/远 `0.05/4500`、默认一人称 FOV 72° | 同靶场 |
| Rover 主 SMR、网格、顶点/子网格 | `RoverBody` → `Rover.fbx/RoverBody`，25,472 / 7 | `RoverBody` → `Wearables/RoverBody0.asset`，25,468 / 12 | 同靶场；本地角色与 bot 使用同一分区网格资产 |
| Rover 槽位 | 衣 `0=T00, 4=T03`，眼 1，**脸 2、睫毛 3、颈 5**，发 6 | 衣 `0–2=T00, 6–8=T03`，眼 3，**脸 4、睫毛 5、颈 9–10**，发 11 | 同靶场 |
| Lily 主 SMR、网格、顶点/子网格 | `LilyBody` → `Lily.fbx/LilyBody`，154,198 / 11 | `LilyBody` → `Wearables/LilyBody0.asset`，154,205 / 18 | 同靶场 |
| Lily 槽位 | 眼 0，**脸 1、睫毛 2、颈 5**；衣发从 3、4、6–10 | 眼 0，**脸 1、睫毛 2、颈 8–10**；衣发从 3–7、11–17 | 同靶场 |
| 材质实例 | `Rover_T02/Rover_Skin/Rover_T00`、`Lily_T01/Lily_Skin/Lily_T04` 都是共享资产 | 对应材质实体 ID 与查看室相同，重复槽位仍复用；多了角色队标 SMR | 与靶场同样复用；队标单独绑定，不改脸颈引用 |
| 可见的主 SMR | layer 31，renderingLayerMask **1**，receiveShadows **true**，cast **On**，light/reflection probe **BlendProbes/BlendProbes**，rayTracingMode **DynamicGeometry** | layer 29，其他同左 | 同靶场 |
| Fringe 和第一人称 | Rover/Lily 都有同一 Fringe 资产的独立 SMR，receiveShadows **false**、cast **Off**，mask 1；没有一人称替身 | Fringe 同左。第一人称时全身改到 layer 30 隐藏，layer 29 的裁剪版身体和 `ShadowsOnly` 复制件各自 MPB 为空；第三人称显示完整 body 和脸 MPB | 同靶场，另核对了可见的 Rover bot |
| 每槽 MPB | 脸/眼/睫毛/Fringe 写 3 个世界向量和头矩阵；适用槽另有 Outline 和 DirectRimFront/Back | 脸/眼/睫毛/Fringe 同样有头空间数据；适用槽有 Outline，无查看室的 DirectRim MPB，沿用原材质 | 同靶场 |
| Volume 来源 | layer 31，`Studio environment` p=0 + 独立 `RenderReviewVolume` 克隆 p=10 | `CompetitiveDay` p=10 + `RenderReviewVolume` 运行时克隆 p=20（附加 GradientSky） | `SunlitStreet` p=10 + 同结构 p=20；DustII 单独调色 |
| 地图光照配置 | 不使用地图 Daylight 作主光；大厅 `Daylight` 仍在相机可见光表 | **有** `OpenDaylight.asset`，authored `Bake sunlight`，大厅光禁用 | **有** `SandstoneDaylight.asset`，authored `Bake sunlight`，大厅光禁用 |

Rover 脸、颈、衣的本会话材质实体 ID 分别为 `568105584918855832`、`568105584918853042`、`568105584918853246`；Lily 对应为 `568105584918851352`、`568105584918857768`、`568105584918852752`。检查的是 `sharedMaterials`，没有调用会创建实例的 `renderer.materials`。Rover 主网格换了，但真实脸槽跟着移动，衣服槽 2 没有脸向量。两张地图中的脸不是卡在材质默认的世界 +Z/+X。

| 环境与角色 | 帧 | 脸槽 | _FaceFrontDirWS XYZ | _FaceRightDirWS XYZ | _HeadCenterWS XYZ |
|---|---:|---:|---|---|---|
| RenderReview Rover | 80054 | 2 | (0.0029, -0.01896, 0.99982) | (0.99858, 0.05333, -0.00189) | (-0.01353, 1.54899, 0.04322) |
| RenderReview Lily | 27431 | 1 | (-0.02114, -0.01523, 0.99966) | (0.99972, -0.0109, 0.02097) | (-0.01659, 1.52036, 0.04673) |
| AimPractice Rover | 55598 | 4 | (0.23552, -0.02315, 0.97159) | (0.97005, 0.06667, -0.23356) | (0.00923, 1.55364, -6.92421) |
| AimPractice Lily | 55598 | 1 | (-0.00014, 0.00021, -1) | (-1, 0.00065, 0.00014) | (-7.99075, 1.5292, 7.92835) |
| DustII Rover | 64750 | 4 | (-0.95721, 0.00015, -0.2894) | (-0.28876, 0.06599, 0.95512) | (20.14089, 4.52134, -20.91288) |
| DustII Lily | 64750 | 1 | (0.64048, 0.00801, -0.76793) | (-0.76796, 0.01136, -0.64039) | (-58.10764, 1.81774, 30.74089) |

头空间三个向量的 MPB W 均为 0，完整矩阵和每槽具体数值另列。Rover/Lily 脸的 `_OutlineWidth` 分别为 `0.0911999941` / `0.096`。查看室脸 `_DirectRimFrontCol` / `_DirectRimBackCol` 的 MPB 向量实测为 `(0.08353512, 0.05087609, 0.0469641946, 0.22)` / `(0.08353512, 0.059253525, 0.08353512, 0.34)`。选取的两角色在三环境均无 `_RimColor` MPB；它不是查看室 `_rim` 点光，也不是这批材质的 DirectRim 参数。RenderReview 与局内均无 Renderer-level MPB。源码上的分岔在 `RenderReviewStage.Select` 与 `AppearancePresenter` 的 `WearablePresenter.Apply → BindClothing → RefreshFaceLighting → BindSurfaces`。

### 1.1 实际 Volume 栈与色彩

| 生效参数 | RenderReview | AimPractice | DustII |
|---|---|---|---|
| Tonemapping | **GranTurismo**，`maxBrightness=1, contrast=.98, linearSectionStart=.18, linearSectionLength=.52, blackPow=1.22, blackMin=0` | 相同 | 相同 |
| Tonemapping 其余字段 | `BT2390 / ACES1000Nits`，`hueShiftAmount=0`，`detectPaperWhite=false, paperWhite=300, detectBrightnessLimits=true, minNits=.005, maxNits=1000`；这些字段的存在不代表当前模式走 ACES | 相同 | 相同 |
| ColorAdjustments | exposure **0**，contrast **0**，saturation **6**，白色滤镜 `(1,1,1,1)`，hueShift 0 | 相同 | exposure **0**，contrast **+8**，saturation **+8**，白色滤镜，hueShift 0 |
| Bloom 阈值 / 强度 / 散射 | **.75 / .52 / .58** | **.75 / .52 / .58** | **1.28 / .14 / .42** |
| Bloom 其余字段 | `BloomDanbaidong`，`skipIterations=1, lumRnageScale=.22, preFilterScale=1.8, blurCompositeWeight=(.3,.3,.26,.15), clamp=65472, tint=(1,1,1,0), highQualityFiltering=true, downscale=Half, maxIterations=6, dirtTexture=null, dirtIntensity=0` | 相同 | 相同 |
| Shadows | **DXR true**，**SubSurface**，characterLayerMask `0x80000000` | **DXR true**，**None**，characterLayerMask `0x20000000` | 同靶场 |
| Shadows 其余字段 | `dirShadowsRayLength=1000, dirShadowPenumbra=.035, characterNormalOffset=.006, characterHalfDirScale=.65, intensity=1, penumbra=.42, perObjectShadowPenumbra=.36, shadowRampTex=DirectionalShadowRamp, scatterRGB=(.28,.10,.08), occlusionPenumbra=.55, denoiser=true, edgeAvoidingWaveletBlur=true` | 同左。保留 scatter 参数不等于启用 scatter | 同靶场 |
| VisualSky / GradientSky | **Gradient / Exposure −.52 EV**，top `(.64,.78,.87)`、middle `(.87,.84,.78)`、bottom `(.67,.63,.58)` | **Gradient / Exposure −.52 EV**，top `(.58,.74,.89)`、middle `(.86,.84,.80)`、bottom `(.62,.60,.57)` | 同靶场 |
| GradientSky 其余字段 | `gradientDiffusion=1, rotation=0, multiplier=1, upperHemisphereLuxValue=1, upperHemisphereLuxColor=(0,0,0), desiredLuxValue=20000, updateMode=OnChanged, updatePeriod=0, includeSunInBaking=false` | 相同 | 相同 |
| 其它色彩项 | LiftGammaGain 三项均 `(1,1,1,0)` 不生效；WhiteBalance `0/0` 不生效；Vignette 强度 0 不生效；ColorCurves 无曲线覆盖；自动 Exposure Off | 相同 | 相同 |
| Fog | Volume `AtmosphericFog.enabled=false`，无独立 `Fog` 生效；`RenderSettings.fog=false` | Volume 雾关；**Unity 雾开**，Exp² `.0045`，RGB `(.83,.87,.92)` | Volume 雾关；**Unity 雾关**，保留序列密度 `.004` 不是运行雾 |

Volume 值来自最终 stack，而非根据 p=10 资产猜测。RayTracingSettings 各环境相同，bias `.006/.03`、扩展阴影/相机剔除均开、方向阴影距离 1000、fallback 1、构建 Automatic / 剔除 None / 距离 1000。`evidence/*.json` 保留了所有读到的组件字段、相应 `overrideState` 和能调用的 `IsActive()`；包括未生效的 Fog、WhiteBalance 等。`LocalGame.MapLight → ApplyMapGrade` 只有 DustII 走 `1.28/.14/.42`。把靶场 `RenderSettings.fog` 暂关，受控 Rover/Lily 采样点无变化；两角色相同现象也出现在已经关雾的 DustII。

### 1.2 灯光与 GPU 天光

| 项目 | RenderReview | AimPractice | DustII |
|---|---|---|---|
| RenderSettings.sun | `Key`，RGB `(1,.985,.965)`，强度 **1.52**，Euler **(30°,146°,0°)** | `Bake sunlight`，RGB `(1,.972,.94)`，**1.48**，Euler **(48°,327°,0°)** | `Bake sunlight`，RGB `(1,.972,.94)`，**1.57**，Euler **(50°,317°,0°)** |
| Sun 阴影 | Soft，半影角直径 **2.2°**，strength **1**，bias/.normalBias `.05/.4`；rendering layers 1，自定义 shadow layers 2 | Soft，**2.2°**，strength **.76**，bias/.normalBias `.05/.4`；rendering/shadow layers 1，未自定义 | 同靶场 |
| 附加方向光 | **1**，LocalMatch `Daylight`，RGB `(1,.964,.895)`，强度 **1.75**，Euler **(48°,327°,0°)**，角径 **.5°**、shadowStrength **.78**，Soft，cullingMask **−1**，renderingLayer **1** | **0**，大厅灯对象存在但 `enabled=false` | **0**，大厅灯对象存在但 `enabled=false` |
| 附加点光 | **2**，Fill `(-2.4,1.35,.9)`、RGB `(.88,.93,1)`、强度 `1.22`、半径 `.85`、base/rim/outline `.09/.12/0`；Rim `(-1.6,2.25,-1.9)`、RGB `(.86,.92,1)`、强度 `1.55`、半径 `.35`、贡献 `0/1/.25`；均 range 9，无阴影，layer mask 1 | **0** | **0** |
| Unity 传统环境 | Flat，ambient `(.36,.37,.39)`，skybox null | Trilight，sky/horizon/ground `(.72,.84,1)/(.74,.77,.87)/(.57,.50,.48)`，`HighClouds` | 同靶场 |
| Danbaidong SkySystem | `GradientSky / GradientSkyRenderer`，hash **−935875711** | `GradientSky / GradientSkyRenderer`，hash **406268236** | 同靶场，27 个有效 SH 系数逐值相同 |
| _AmbientProbeData | 读到真实非零 diffuse buffer，7×float4、stride 16，无黑色回退 | 同结构，非零 | 同靶场 |

三盏查看室附加光不是根据 Hierarchy 计数推断。使用同一相机的 SRP culling 参数读回 `visibleLights`，帧 `80052` 返回 `Daylight, Key, Rim, Fill`，`Key` 是 `RenderSettings.sun`，`Daylight` 仍在可见方向灯表。对应线性 `finalColor` RGB 分别为 `Daylight (1.75, 1.61009, 1.36072)` 与 `Key (1.52, 1.46865, 1.40177)`。查看室相机的物体层 31 没有隔断 `Daylight.cullingMask=-1`；角色和两束方向光的 rendering layer 都是 1。两个局内环境的有效灯总数均是 1。

| GPU SH 打包向量 | RenderReview | AimPractice / DustII |
|---|---|---|
| s0 · SHAr | (-0.0008185, -0.00582514, 0.0038366, 0.4379524) | (-0.00078842, -0.00774398, 0.00376353, 0.41802758) |
| s1 · SHAg | (-0.000805, 0.02875469, 0.00377543, 0.44557557) | (-0.00079417, 0.02684567, 0.00374635, 0.4346136) |
| s2 · SHAb | (-0.00075244, 0.0556426, 0.00356481, 0.4357845) | (-0.00077663, 0.06135318, 0.00365599, 0.44264525) |
| s3 · SHBr | (-0.00001534, 0.00056921, 0.0140868, -0.00054055) | (-0.00001291, 0.00056334, 0.01701556, -0.0005318) |
| s4 · SHBg | (-0.0000199, 0.00055169, 0.00884119, -0.00051302) | (-0.00002116, 0.00054835, 0.0111342, -0.00050287) |
| s5 · SHBb | (-0.00001306, 0.00051836, 0.0036275, -0.00046291) | (-0.00002566, 0.00052706, 0.00460592, -0.00047888) |
| s6 · SHC | (0.0138295, 0.00855953, 0.00333153, 1) | (0.01678651, 0.01087248, 0.0043097, 1) |

按 shader 的 `SampleSH9` 解码，世界 +Y 方向的线性 RGB 为 (0.4183, 0.4658, 0.4881) vs (0.3935, 0.4506, 0.4997)，世界 +Z 为 (0.4559, 0.4582, 0.4430) vs (0.4388, 0.4495, 0.4509)。这是角色 Forward pass 绑定的 `_AmbientProbeData`，不是 Inspector 的 Flat/Trilight 颜色，也不是传统 `RenderSettings.ambientProbe`。快照中的 `ambientProbeIsReady` 为 false，但 buffer 有效、不是黑色回退、可读出非零系数。不能据这个布尔值断言没天光。替换成查看室 GradientSky 的同帧 A/B，脸中央只变化约 0–1.4 个 sRGB 码值。

## 2. Rover 脸颈色差的数学与实测根因

### 2.1 同主光角度下的像素

角度是以头部 `HeadMount.forward` 水平投影为零点，绕世界 +Y 测量光线来向的方位；所有下面三行主光仰角严格设为 **50°**，各环境保留各自太阳颜色、强度和其余渲染设置。+45° 是 3/4 顺光，+90° 正侧光，+150° 近逆光。RGB 是最终 sRGB 8-bit 码值。脸取 3 个 7×7 patch 平均，颈取跨三环境都命中 `Rover_Skin` 的 `UV0 (.51730,.24876)` 处 7×7 平均。使用 `BakeMesh` + 射线确认中心材质；落在脸或衣的候选颈点未进入总表。

| 方位 | RenderReview 脸 / 颈 | AimPractice 脸 / 颈 | DustII 脸 / 颈 |
|---|---|---|---|
| +45° | (242.7, 201.6, 182.1) / (241, 205.7, 187.1) | (194, 155.6, 143.8) / (203.9, 156.9, 146.6) | (203.7, 159.9, 146.4) / (214.8, 160.9, 148.9) |
| +90° | (243, 194.8, 175) / (241.4, 198.9, 183.7) | (192.8, 147.4, 134.9) / (203.9, 156.9, 146.6) | (202.7, 150.4, 136.8) / (214.8, 160.9, 148.9) |
| +150° | (239, 184, 169) / (240.9, 198.6, 181.6) | (186, 140, 130.3) / (203.9, 156.9, 146.7) | (194.4, 143.3, 132) / (214.8, 160.9, 148.9) |

原生灯位下，查看室约 `−34.17°/30°`，脸 `(242,207.7,188.9)` / 颈 `(240.5,214.8,200.1)`；靶场约 `+133.37°/48°`，脸 `(186,140,130.3)` / 颈 `(203.5,156.5,146.3)`；DustII 约 `−116.18°/50°`，脸 `(200.8,148.9,135.5)` / 颈 `(222.7,175.2,161.7)`。**查看室也不是所有角度零接缝**。它的原生 Key 更接近顺光，额外大厅方向光又把脸颈都抬亮；角度强制到 +150° 时仍能量出差异。关闭额外灯后在同一个 +150°/50° 的查看室，马上出现脸 `(188,143,133.1)` / 颈 `(205.4,159.4,149.3)`，已非常接近靶场。

### 2.2 两项叠加，衰减不是由贴图丢绑触发

- **直接项是 SDF 方位先决定明暗，仰角与 Fringe 不是逆光时的主因。** `PBRToonFace.shader:322–326,402–477` 先归一化主光的 XZ 分量。面向阈值 `t=saturate(.42−.5·dot(L_xz_normalized, F_xz))`，仰角不进这个阈值。+45/+90/+150° 的 t 约为 `.06645/.42/.85301`。从 Rover 的 GPU SDF 纹理按三个实际 face UV1（`_FaceSdfUV3=0`，镜像后取样）读得 `R=.53625/.51373/.48231`、`A=1`。将它们代入源码 `1/(1+100000^(−3·.55·(R−t)))`，顺光约 `.9996–.9999`、侧光 `.766–.901`、逆光仅 `.00087–.00243`。这是 SDF 权重，不是输出亮度或“全脸 0% 照明”。
- **仰角有次要的形体塑形效应，且依赖角度。** 公式为 `halfLambert=.5+.5·N·L`，`form=lerp(1,smoothstep(.24,.88,halfLambert),.46)`。用 DustII 烘出网格的中心法线代入，+45°/50° 时三个脸点 form 约 `.846/.794/.629`，降低至 30° 变 `.921/.878/.734`。逆光三点在 50° 时 form 都是 `.54`，但此时 SDF 已接近零；去掉 form 或降仰角对最终 ROI 没有效果。Rover 脸 `_SceneShadowWeight=0`，所以 face diffuse 的 scene shadow 混合项是 1；`FS_Mesh` 保留 Fringe 路径且 `_FringeShadowWeight=.5`，但实际拿掉 Fringe 代理，顺光和逆光的脸中央 RGB 都没变。不排除刘海覆盖的其它像素有局部效果。
- **间接项的实际系数相差 1.699×。** 脸 `occlusion=_Occlusion=.58`；颈走 `PBRToonBase.shader:469–476`，实机读 GPU `Rover_Skin_PBRMask` 的三个颈 UV 都得到蓝通道 **.980392**，不是 .985 原始贴图值。`lerp(1−.75,1,.980392)=.985294`，`.985294/.58=1.698783`。两边漫反射强度都为 `.5`，`_EnvColorLerp=.15`，`_IndirDiffUpDirSH=.2`，所以仅 AO×漫反射强度就是 **.29 vs .492647**。`PBRToon.hlsl:135–175` 中间接镜面也乘这个 occlusion，颈的 `_IndirSpecIntensity=.055`、脸 `.025`。1.699× 是相同入射和底色假设下的遮蔽比，不是最终屏幕 RGB 倍数。两边纹理底色、法线、阴影 ramp 与后处理仍不同。脸正向 diffuse 的 shadow ramp 实际启用 `_SHADOW_RAMP`，`S=lerp(1,min(SDF,Scene,Fringe)*form,.59)` 再查 ramp；它并非简单把全部光照乘 SDF。
- **颈用另一阴影函数。** Base 路径以法线 `halfLambert` 和场景阴影取 min，再进本材质的 ramp；不读脸 SDF 或 Fringe flag。`_MainLightColorLerp` 只是 `lerp(lightColor,_SelfLight,w)`，把脸 `.24` 改成颈的 `.18` 对逆光 ROI 最大不足 1 码值。贴图槽位已修复，主太阳高角度也不足以单独解释这条界线。

| 同帧单变量 A/B，左脸 / 右颈 | AimPractice 帧 77384 | DustII 帧 72850 |
|---|---|---|
| 基线（+150°, 50°） | (186, 140, 130.3) / (203.9, 156.9, 146.7) | (194.4, 143.3, 132) / (214.8, 160.9, 148.9) |
| 太阳仰角 50°→30° | (186, 140, 130.3) / (203.9, 156.9, 146.7) | (194.4, 143.3, 132) / (214.8, 160.9, 148.9) |
| 仅禁用 Fringe 代理 | (186, 140, 130.3) / (203.9, 156.9, 146.7) | (194.4, 143.3, 132) / (214.8, 160.9, 148.9) |
| 仅 `_FaceFormWeight=0` | (186, 140, 130.3) / (203.9, 156.9, 146.7) | (194.4, 143.3, 132) / (214.8, 160.9, 148.9) |
| 仅 `_MainLightColorLerp=.18` | (186, 140, 130) / (203.9, 156.9, 146.7) | (195, 143.7, 132) / (214.8, 160.9, 148.9) |
| 仅脸 `_Occlusion=.99` | (198, 152.7, 142.7) / (203.9, 156.9, 146.7) | (207.4, 156.2, 145.7) / (214.8, 160.9, 148.9) |
| 脸 `_ShadowStrength=0`（诊断） | (194, 163, 151.7) / (203.9, 156.9, 146.7) | (204, 169, 155) / (214.8, 160.9, 148.9) |
| 脸与颈间接漫反射/镜面强度归零（诊断） | (166, 121, 110) / (171.9, 123, 112.9) | (174, 122, 109) / (179.9, 125.2, 112.9) |
| 仅换成查看室 GradientSky | (186, 140, 130) / (204.9, 157.1, 145.9) | (195, 144, 131.7) / (215.8, 161, 148.9) |
| 基线（+45°, 50°） | (194, 155.6, 143.8) / (203.9, 156.9, 146.6) | (203.7, 159.9, 146.4) / (214.8, 160.9, 148.9) |
| 顺光太阳仰角 50°→30° | (194.2, 159.5, 147.8) / (203.9, 156.9, 146.6) | (204.7, 164.4, 150.9) / (214.8, 160.9, 148.9) |
| 顺光仅 `_FaceFormWeight=0` | (194, 163.6, 152) / (203.9, 156.9, 146.6) | (204.1, 169, 156.1) / (214.8, 160.9, 148.9) |

两张地图的逆光同帧数据都显示，只补脸 AO 项，脸上升约 **12–14** 码值；把两边间接项关掉，颈与脸的 G 差分别由 **16.9→2.0** 和 **17.6→3.2**。独立关闭脸的阴影权重，G 又分别增加约 **23** 与 **26**。这两组干预共同证明是 **脸部 SDF 直射项与脸颈不一致的间接项**，而不是二选一。A/B 的增量经过 tonemapping，不应线性相加。

## 3. Lily 等局内为何显灰

**最大、已隔离的差异是查看室多一盏全强度方向光。** `RenderReviewStage` 创建 Key 并设为 sun，`LocalGame.OpenRenderReview` 只清大厅相机 culling/Volume/post，不关大厅 Daylight；Danbaidong 的角色 Base/Face/Hair Shader 逐个累加可见方向灯，脸 SDF 则仍取主光方位。局内 `MapLight(true)` 会明确禁用大厅 Sun 并改用地图 Sun。这同时解释了皮肤、头发和衣服少了一整层照明，不能从同名 Volume 或材质推导出同样画面。

Lily 的 **+45° 方位 / 50° 仰角** 三环境脸部实测为 **(241, 219.3, 205.8) / (193, 173, 165.3) / (203.9, 179.8, 170.8)**。将平均 sRGB 解码后求近似线性 Rec.709 Y，为 **0.739 / 0.439 / 0.483**，是实实在在的亮度差，不是 DustII 把饱和度调低。原生查看室只关 `Daylight`，Lily 下降约 **(45,42,37)** 个码值；只关 Fill/Rim，所选中央皮肤 ROI 未见可用量级的变化。反方向验证是在局内保持原世界太阳，仅加一盏角色隔离方向灯。如下为 Lily 同帧 Face RGB。

| 单变量 | AimPractice | DustII |
|---|---|---|
| 基线 | (193, 173, 165.3) | (203.9, 179.8, 170.8) |
| 互换室内/室外 Bloom | (193, 173, 165.3) | (203.9, 179.8, 170.8) |
| 加 Stage 同值的 Fill/Rim | (193, 173.2, 165.5) | (204, 180, 170.9) |
| 换 Stage 天光颜色 | (194.4, 173.5, 164.4) | (204.7, 180.3, 170.3) |
| 打开 SubSurface ShadowScatter | (193, 173, 165.3) | (203.9, 179.8, 170.8) |
| 仅加角色方向补光试片 | (241, 226.7, 216.6) | (249, 238.6, 226.5) |

- **Bloom 不是人物整体灰的根因。** 靶场参数与查看室完全相同却仍暗；DustII 改回查看室的 Bloom，在 Lily 的同帧脸 ROI 无变化。查看室换 DustII Bloom 的 Rover 脸变化约 `(−3,0,0)`；Bloom 可影响高光外溢，不能补回方向照明。
- **Fill/Rim 和 2× 是次要项。** 前者在脸中央贡献非常小，轮廓和发梢仍可以有用；2× 改变边缘/细纹采样。本次 544×544 同分辨率对照仍有大量亮度差，分辨率不是原因。
- **不是靶场没 Daylight，也不是明显更弱的 GPU 天光。** 靶场有 `OpenDaylight`，两张地图天光 SH 完全相同；查看室的 SH 差异小，且仅换 SH 的 A/B 不足以复现。两图都验证了 阴影散射的备选解释不成立于所测脸点，`ShadowScatterMode` 改换未抬亮脸。不是所有角色所有像素都采样过，Lily 与 Rover 是本次直接像素证据，其余使用同一方向光循环的材质共用这条机制。

## 4. 最干净的修复方案

1. **先把参考灯光变成显式配置。** 查看室不要继续借用大厅 `Daylight`；用局部创建的显式辅助方向灯重建当前参考组合，再屏蔽外部方向灯。把主光、角色方向补光、轮廓点光与天气解耦，明确这几个量，使大厅后续调光不会连带改变查看室参考。
2. **局内先用独立角色 Rendering Layer 补光，世界太阳与后处理不动。** 给可见角色渲染器和补光采用专用 rendering-layer bit，保留现有世界主光接收与投影配置。不要只改 GameObject.layer，也别复用正式的 `MainLightShadows` bit。按姿势和亮度验收并降低试片强度，避免加一盏满功率灯把某些顺光脸过曝。DustII 同帧隔离方向灯试片，Rover 脸/颈从 `(203.7,159.9,146.4)/(214.8,160.9,148.9)` 到 `(250,221.1,200.5)/(249.9,223.9,204.8)`；右侧卷帘墙 `170×270` 区域里 **45,900 像素逐通道完全不变**（平均绝对差 0，最大差 0）。试片证明隔离有效，但强度 1.75 不是建议直接上线的值。
3. **Rover 独立修脸颈，别用全局亮度掩盖。** 让脸和颈共用相近的间接漫反射基线，先用脸单槽 MPB 调整有效 AO，保留 SDF 与 Fringe，再按三个方位微调脸 ramp 暗端。`.99` 试值能缩小逆光亮度差，顺光可能让脸反超颈，应以三个方位和至少一张阴影截图同时验收。无需回退 `WearablePresenter` 分区或改 FBX。
4. **字面 1:1 只对齐同角度参考。** 短期让角色肤色和亮度在同机位同方位收敛。若要求独立于地图太阳的精确参考，角色 SDF 要支持独立的角色 Key 方向（当前 `GetMainLight()` 仍指地图太阳），并为角色单独控制色调/高光响应。若产品还要求复刻查看室的柔光，则在 HDR Bloom 预滤时用可见角色遮罩，只让角色用 `.75/.52/.58`，DustII 世界保留 `1.28/.14/.42` 与原调色。不要让整个地图共用室内滤镜，世界几何和阴影仍保留实战条件。临时把地图主光也换成查看室 Key 的 `studioPair` 可以重现大部分差异，但会影响墙面，只用于诊断。

建议验收用同机位、同 pose、相对方位 +45/+90/+150° 复跑，用脸颈色差和墙面 ROI 两个指标评审；目标可先定为与参考皮肤 RGB 各通道误差 ≤3 且世界墙面误差 ≤1，分别核对 DXR 和 raster。这里的绝对值是建议验收线，不是已达标的承诺。

### 源码定位与恢复确认

- 模型/槽位　`Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs:273–303,360–386`、`Assets/Scripts/Presentation/Characters/AppearancePresenter.cs:86–143,181–205`、`CharacterFaceLighting.cs:54–113`。
- 场景光、色彩与隔离　`Assets/Scripts/Presentation/Match/LocalGame.RenderReview.cs:15–32`、`LocalGame.cs:237–369,448–493`、`Assets/SoftEnvironment/DaylightPalette.cs:31–48`。舞台灯 `RenderReviewStage.cs:112–159,306–347`。
- 管线　`Packages/com.unity.render-pipelines.danbaidong/Runtime/Lighting/CharacterForwardLighting.cs:103–104`、`Runtime/Sky/SkySystem.cs:280–289,509–522,624`、`Runtime/Lights/GPULightsDataBuildSystem.cs:105–159`；着色公式见同包 `Shaders/Material/PBRToon/PBRToonFace.shader`、`PBRToonBase.shader`、`PBRToon.hlsl`。
- **验证与恢复**　实际使用 `manage_editor(play/stop)`、`execute_custom_tool(execute_code)` 和 `mcpforunity://editor/state`。三环境均采到，另有 6 组同帧像素对照。未运行 Unity Test Runner、项目重编译或 Player 构建。已退出 PlayMode，原 `Assets/Scenes/Maps/BroadcastStation/BroadcastStation.unity` 恢复为唯一活动场景且 `isDirty=false`。无仓库文件改动或临时脚本，前后 `git status --porcelain=v1 --untracked-files=all` 都是 771 项、同一哈希 `44079929479d5523f9826102a39d4993a92ff96d`（已有改动未动）。
