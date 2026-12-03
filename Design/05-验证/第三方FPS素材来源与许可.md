# v23 现成资产清单

2026-12-01 · AnimeCS 第一阶段 · Unity 6000.5.5f1 / Direct3D12。

- `Assets/Content/Audio/FPS/` 有 28 条 AudioClip，2.78 MB。
- `Assets/Content/Art/FPS/` 有 28 条 AnimationClip，来自 4 个 .anim 和 24 个动作 FBX，29.29 MB。
- 两个资产目录合计 32,072,395 字节（32.07 MB），含版权声明和 Unity 生成的 .meta。不含临时下载与 Library 缓存。
- 第三人称采用 FPS Sample 原生持枪八向跑和待机／瞄准／换弹，未重复导入不带持枪八向的 Quaternius Standard。八向跑不是走路或蹲走。
- 逐文件下载源与许可见 [音频版权声明](../../Assets/Content/Audio/FPS/THIRD_PARTY_NOTICES.md) 和 [动画版权声明](../../Assets/Content/Art/FPS/THIRD_PARTY_NOTICES.md)。音频 CC0，AFP MIT，FPS Sample Unity Companion License。

## AudioClip

Unity 对象名与不含扩展名的文件名相同。时长、采样率和声道来自 Unity。峰值为工作区 WAV/OGG 经 FFmpeg 浮点解码后由 Python 测得的样本峰值。28 条均为 DecompressOnLoad，已用 GetData 读出有效样本。

| Assets 路径 | 秒 | Hz / 声道 | 峰值 dBFS | 播放用途 |
|---|---:|---|---:|---|
|`Assets/Content/Audio/FPS/Fire/shot_pistol_01.wav` | 1.205 | 44,100 / 1 | -1.31 | .357 Magnum 单发实录 |
|`Assets/Content/Audio/FPS/Fire/shot_pistol_suppressed_01.wav` | 0.550 | 48,000 / 1 | -3.22 | Sunset Editorial 档案中标注带消音器的手枪单发，型号未记载 |
|`Assets/Content/Audio/FPS/Fire/shot_pistol_suppressed_02.wav` | 0.349 | 48,000 / 1 | -3.22 | Sunset Editorial 档案中标注带消音器的手枪单发，型号未记载 |
|`Assets/Content/Audio/FPS/Fire/shot_rifle_01.wav` | 0.895 | 48,000 / 2 | -1.31 | AK-47 户外近录单发 |
|`Assets/Content/Audio/FPS/Fire/shot_rifle_02.wav` | 0.890 | 48,000 / 2 | -1.31 | AK-47 户外近录单发 |
|`Assets/Content/Audio/FPS/Fire/shot_shotgun_01.wav` | 0.904 | 48,000 / 1 | -1.31 | 飞碟射击现场霰弹枪实录，第一发 |
|`Assets/Content/Audio/FPS/Fire/shot_smg_01.wav` | 1.708 | 44,100 / 1 | -1.31 | Beretta M12 冲锋枪单发实录 |
|`Assets/Content/Audio/FPS/Fire/shot_sniper_01.wav` | 1.419 | 48,000 / 1 | -1.21 | M2010 狙击枪户外单发，原录音 Stephen Wright |
|`Assets/Content/Audio/FPS/Fire/shot_sniper_02.wav` | 1.700 | 44,100 / 2 | -1.21 | 中央底火步枪单发，狙击备用 |
|`Assets/Content/Audio/FPS/Foley/bolt_rack.wav` | 0.437 | 48,000 / 1 | -2.62 | 半自动手枪滑套拉动与释放（实录） |
|`Assets/Content/Audio/FPS/Foley/dry_fire.wav` | 0.385 | 44,100 / 1 | -3.61 | S&W 手枪空仓扳机实录 |
|`Assets/Content/Audio/FPS/Foley/mag_in.wav` | 0.590 | 44,100 / 1 | -2.85 | 同一录音者与手枪的弹匣推入实录 |
|`Assets/Content/Audio/FPS/Foley/mag_out.wav` | 0.449 | 44,100 / 1 | -2.85 | S&W 手枪弹匣拔出实录 |
|`Assets/Content/Audio/FPS/Foley/weapon_draw.wav` | 1.059 | 48,000 / 2 | -3.48 | 枪套拔枪实录，含皮革摩擦与金属响 |
|`Assets/Content/Audio/FPS/Impacts/casing_concrete.wav` | 0.780 | 48,000 / 1 | -2.62 | 9 mm 弹壳落在混凝土面并二次弹跳 |
|`Assets/Content/Audio/FPS/Impacts/impact_metal_01.ogg` | 0.351 | 44,100 / 2 | -0.96 | Impact Sounds 短金属命中 |
|`Assets/Content/Audio/FPS/Impacts/impact_metal_02.ogg` | 0.252 | 44,100 / 2 | -0.95 | Impact Sounds 短金属命中 |
|`Assets/Content/Audio/FPS/Footsteps/step_concrete_01.ogg` | 0.106 | 44,100 / 2 | -0.93 | Impact Sounds 混凝土单步 |
|`Assets/Content/Audio/FPS/Footsteps/step_concrete_02.ogg` | 0.108 | 44,100 / 2 | -1.21 | Impact Sounds 混凝土单步 |
|`Assets/Content/Audio/FPS/Footsteps/step_concrete_03.ogg` | 0.113 | 44,100 / 2 | -0.99 | Impact Sounds 混凝土单步 |
|`Assets/Content/Audio/FPS/Footsteps/step_metal_01.wav` | 0.472 | 48,000 / 1 | -4.58 | 金属结构单步实录 |
|`Assets/Content/Audio/FPS/Footsteps/step_metal_02.wav` | 0.488 | 48,000 / 1 | -4.58 | 金属结构单步实录 |
|`Assets/Content/Audio/FPS/Footsteps/step_metal_03.wav` | 0.486 | 48,000 / 1 | -4.58 | 金属结构单步实录 |
|`Assets/Content/Audio/FPS/Footsteps/step_stone_01.ogg` | 0.332 | 44,100 / 2 | -0.11 | 石面单步实录 |
|`Assets/Content/Audio/FPS/Footsteps/step_stone_02.ogg` | 0.357 | 44,100 / 2 | -0.85 | 石面单步实录 |
|`Assets/Content/Audio/FPS/Footsteps/step_wood_01.ogg` | 0.250 | 44,100 / 2 | -0.92 | Impact Sounds 木板单步 |
|`Assets/Content/Audio/FPS/Footsteps/step_wood_02.ogg` | 0.252 | 44,100 / 2 | -1.00 | Impact Sounds 木板单步 |
|`Assets/Content/Audio/FPS/Footsteps/step_wood_03.ogg` | 0.251 | 44,100 / 2 | -0.90 | Impact Sounds 木板单步 |

全部是一次性样本。按换弹事件触发 `mag_out`、`mag_in`、`bolt_rack`，`dry_fire` 用于空仓扳机反馈，`casing_concrete` 用于弹壳碰地。脚步按落脚事件与地表选择变体。

## AnimationClip

FBX 的 Clip 是子资产，按表中 GUID 和 fileID 或用 `AssetDatabase.LoadAllAssetsAtPath(path)` 按 Clip 名绑定。AFP 可直接 `LoadAssetAtPath<AnimationClip>(path)`。曲线数是 Unity 验证存在关键帧的 Float 曲线数。所有 Clip 的 Object Reference 曲线数均为 0。

| Assets 路径 | Clip | 秒 / fps | 骨架 / 曲线 / 绑定路径数 | 播放 | GUID / fileID |
|---|---|---|---|---|---|
|`Assets/Content/Art/FPS/Camera/AFP/CrouchWalk.anim` | `CrouchWalk` | 1.000 / 60 | AFP 根枢轴 / 3 / 1 | 循环 | `cdc58f3da80cbbb43b5eff11211e015e` / `7400000` |
|`Assets/Content/Art/FPS/Camera/AFP/Idle.anim` | `Idle` | 1.000 / 60 | AFP 根枢轴 / 3 / 1 | 循环静态姿势 | `b7daf3190336f82448f1bd13b730b0d4` / `7400000` |
|`Assets/Content/Art/FPS/Camera/AFP/Run.anim` | `Run` | 0.667 / 60 | AFP 根枢轴 / 3 / 1 | 循环 | `fa8af1055679d004fa98932d8782b88a` / `7400000` |
|`Assets/Content/Art/FPS/Camera/AFP/Walk.anim` | `Walk` | 1.000 / 60 | AFP 根枢轴 / 3 / 1 | 循环 | `5c46e7cbcda5c424a81c17ebced6d5ba` / `7400000` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Idle.anim.fbx` | `Idle` | 60.000 / 30 | TF1P 手臂 Generic / 928 / 97 | 循环 | `f8ec8413d37bb254b81fbb99ee939199` / `-3100369314251171874` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Idle_Weapon.anim.fbx` | `Idle_Weapon` | 60.000 / 30 | TF 武器 Generic / 153 / 17 | 循环 | `07b2e28c132861746a4d3cb62f8a918a` / `-3719742180225870310` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Reload.anim.fbx` | `Reload` | 2.000 / 30 | TF1P 手臂 Generic / 928 / 97 | 一次性 | `dc81598be6093f74bafeeafdae29c1b6` / `229770723416056496` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Reload_Weapon.anim.fbx` | `Reload_Weapon` | 2.000 / 30 | TF 武器 Generic / 153 / 17 | 一次性 | `4bce98fe129ff58498323acf63e7097f` / `438493139890225395` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Run.anim.fbx` | `Run` | 0.600 / 30 | TF1P 手臂 Generic / 928 / 97 | 循环 | `c8f0e09ea7116bc4ea035629a8e8baaf` / `5522812681064789136` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Run_Weapon.anim.fbx` | `Run_Weapon` | 0.600 / 30 | TF 武器 Generic / 153 / 17 | 循环 | `b4988ce3f6ad3e049a331c108d8c6b26` / `1337541169187488177` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--ScopeAim.anim.fbx` | `ScopeAim` | 0.033 / 30 | TF1P 手臂 Generic / 928 / 97 | 单帧瞄准姿势 | `19adf9716437967429302a981fff6422` / `-2212288939442744410` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--ScopeAim_Weapon.anim.fbx` | `ScopeAim_Weapon` | 0.033 / 30 | TF 武器 Generic / 153 / 17 | 单帧瞄准姿势 | `fc5dca6fce954864d839e081b264a35d` / `3540661539027198621` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Shoot.anim.fbx` | `Shoot` | 0.933 / 30 | TF1P 手臂 Generic / 928 / 97 | 一次性，带 Additive 参考帧 | `3b496caaadbda3845a3307a72dfb8758` / `-3704289112126983070` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Shoot_Weapon.anim.fbx` | `Shoot_Weapon` | 0.933 / 30 | TF 武器 Generic / 153 / 17 | 一次性 | `e53f344a371dac941a0fa0d4661a9227` / `2463953103541565871` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Sprint.anim.fbx` | `Sprint` | 0.467 / 30 | TF1P 手臂 Generic / 928 / 97 | 循环 | `f93aee62cde40204cb7d31ae1c921cb7` / `-8086047558812005389` |
|`Assets/Content/Art/FPS/FirstPerson/Terraformer/Firstperson--Sprint_Weapon.anim.fbx` | `Sprint_Weapon` | 0.467 / 30 | TF 武器 Generic / 153 / 17 | 循环 | `862d14e7b0d23ab4abec727889aab9c9` / `7381268128246792388` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_E.anim.fbx` | `Run_E` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `cf0235fcff13da645b75e819cc78313d` / `2589030676165505820` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_N.anim.fbx` | `Run_N` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `5cddd21a2d6a1c74a8b71af86494dbc8` / `6564411413370888346` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_NE.anim.fbx` | `Run_NE` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `901d42c18d83b11459931222ddcbdaf9` / `-1516607024341398942` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_NW.anim.fbx` | `Run_NW` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `f70866e36303a36438634ac43c338d9c` / `280466557467056306` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_S.anim.fbx` | `Run_S` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `e3113d899283af641b04eda291cfaebe` / `-8704978693243160924` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_SE.anim.fbx` | `Run_SE` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `463707677eee83a42922a2e7f65e3438` / `310194702715720006` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_SW.anim.fbx` | `Run_SW` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `93f91e22031543643b95bf25dde4d5a2` / `-8797101613534645360` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Locomotion--Run_W.anim.fbx` | `Run_W` | 0.600 / 30 | TF3P Humanoid / 146 / 1 | 循环 | `ed7ab559db8d9574689956a26980f383` / `-4509925718365105540` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Aim_Mid.anim.fbx` | `Aim_Mid` | 0.267 / 30 | TF3P Humanoid / 136 / 1 | 一次性，带 Additive 参考帧 | `4e5148c65e163e64ca5a9a6d8fdd1bc3` / `1202485215534647483` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Idle.anim.fbx` | `Idle` | 20.000 / 30 | TF3P Humanoid / 135 / 1 | 循环 | `1830b2546e6b125488ac4b01035e5dfc` / `-3100369314251171874` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Reload.anim.fbx` | `Reload` | 1.467 / 30 | TF3P Humanoid / 142 / 1 | 一次性 | `65b5a98f4da689d48b907c59f929a5eb` / `229770723416056496` |
|`Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Reload_Weapon.anim.fbx` | `Reload_Weapon` | 1.467 / 30 | TF 武器 Generic / 156 / 17 | 一次性 | `ea1ac9aa711d57a46a922d48611c3da9` / `438493139890225395` |

### 轨道与复用

- **AFP 根枢轴**　空相对路径的 `localEulerAnglesRaw.x/y/z` 三条轨道，只动表现用镜头枢轴的本地旋转。没有 FOV 或位置曲线。原版 `Idle` 的 t=0 静态姿势以相同数值持帧到 1.000 s，没有新增可见动作。
- **TF1P 手臂 Generic**　130 个 Transform，含 FBX 根节点。顶层 `Skeleton`，由 `Skeleton/Hips/Spine/Chest/UpperChest` 分出双肩、上臂、前臂、手和指骨。另有 `Skeleton/Camera`、`Skeleton/Root_Motion`、双手 `*_Hand_Attach/*_Offhand_IK`。必须按源相对路径绑定到表现骨架，不能作为 Humanoid 肌肉曲线直接重定向。
- **TF 武器 Generic**　25 个 Transform，含 FBX 根节点。`Skeleton/Main` 下有 `Magazine`、`Slide`、`Trigger`、`Bullit_Spawn`（上游拼法）与附件轨道。1P 手臂和同名武器 Clip 对齐启动。1P、3P 的 `Reload_Weapon` 长度不同，应按路径绑定。
- **TF3P Humanoid**　11 个动作各有有效 Avatar，使用上游 T-pose 与 52 骨映射。Animator 根路径的曲线含肌肉、`RootT/RootQ` 和手脚 IK。八向跑均为 0.600 s 循环，2D Blend Tree 用本地 X/Z 速度，N 对应 +Z，E 对应 +X。角色由现有代码移动时关闭 `Animator.applyRootMotion`。瞄准和换弹可用上半身 Avatar Mask 叠加。未带入上游人形动画事件或 Animator Controller。
- **参考帧**　`Shoot` 手臂使用第 0 帧作为 Additive 参考，`Aim_Mid` 使用第 4 帧。1P 两条 `ScopeAim` 动画是原生一帧瞄准姿势，不是举枪过渡。所有 FBX 均未导入网格、材质或贴图。

## 定向验证

- Python + FFmpeg 解码检查 28 条音效，全部非空，44.1 或 48 kHz，成品未检出数字满幅削波。首批有平顶削波的实录母带未入库。保留采样或裁切、端点淡变、调整电平余量，未合成音效。
- `unityMCP/refresh_unity(mode="force", scope="all", compile="request")` 完成一次编译。原 DX12 会话就绪后用 `unityMCP/execute_code` 重导并核对 56 个媒体文件，28/28 AudioClip 可加载和读取，28/28 AnimationClip 时长、帧率与曲线有效。
- `unityMCP/read_console(types=["error"])` 最终返回 0 条。未运行玩法测试、Player 构建或 batchmode，未绑定现有角色或改动场景。
