局内歪头来自 **`Stand--Idle` 持枪姿态保留的头颈侧倾**。第一人称走跑晃动的主项是 **普通满速就会采样的 `Sprint_Weapon`**。肩腋拉扯最直接的代码路径是 **IK 超距时无上限地平移上臂根**，不是腿部烘焙的 28%。

## 1. Mishty 局内歪头

**确切根因**

- Base Layer 没有独立 `Idle` 状态。默认 `Ground` 经站蹲树进入「站立移动」，站立零速 `(0,0)` 用 `AnimeIdle`。但 `Upper Body` 默认 `Hold` 是权重 `1` 的 Override，遮罩包含 `Head`，所以正常持枪时上层的头颈姿态才是主因。`Locomotion.controller` L199、L35000–35008、L69626、L69654、L138605、L138631、L172873；`LocalBodyBake.cs` L39–51。 [Locomotion.controller](sandbox:/E:/project/AnimeCS/Assets/Content/Art/Characters/Locomotion.controller) · [LocalBodyBake.cs](sandbox:/E:/project/AnimeCS/Assets/Editor/LocalBodyBake.cs)
- 烘焙明确把 `AnimeIdle` 放进零速节点，把 **`Stand--Idle`** 放进 `Hold`。`Stand--Aim_Mid` 只导入并收入资源清单，`AnimePose` 是展示控制器的状态，都没接到局内 `Hold`。`FpsPresentationBake.cs` L44–45、L61、L75、L201–205、L238、L407–412；`AnimeShowcaseBake.cs` L99–100。 [FpsPresentationBake.cs](sandbox:/E:/project/AnimeCS/Assets/Editor/FpsPresentationBake.cs) · [AnimeShowcaseBake.cs](sandbox:/E:/project/AnimeCS/Assets/Editor/AnimeShowcaseBake.cs)

| 原始 FBX take | Neck `Lcl Rotation.Z` | Head `Lcl Rotation.Z` |
|---|---:|---:|
| Base `AnimeIdle` | −1.352° 至 −0.510° | −1.204° 至 +0.115° |
| **Hold `Stand--Idle`** | **恒定 −1.918°** | **−5.808° 至 +0.591°**，首帧 −1.806° |
| 未接入 `Hold` 的 `Stand--Aim_Mid` | 恒定 −1.918° | −9.158° 至 −1.714° |

这些是二进制 FBX 的骨骼局部 Z 键值，不是截图里的角度，不能把两列直接相加。导入 take 和控制器引用可在 `.meta` 核对。 [AnimeShowcaseMotions.fbx.meta L64–68](sandbox:/E:/project/AnimeCS/Assets/Content/Art/Characters/AnimeShowcaseMotions.fbx.meta) · [Stand--Idle.anim.fbx.meta L35–39](sandbox:/E:/project/AnimeCS/Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Idle.anim.fbx.meta) · [Stand--Aim_Mid.anim.fbx.meta L35–39](sandbox:/E:/project/AnimeCS/Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Aim_Mid.anim.fbx.meta)

`Look()` 只在 Spine 上抵消 `85%` 的骨盆旋转，再把瞄准 yaw/pitch 叠到已有骨骼旋转上。它**没有去除 Neck/Head 原有 roll**，也不会逐帧累积，上帧局部旋转会恢复。 [CharacterRig.cs L205–235](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/CharacterRig.cs)

**核心原文** — `CharacterRig.cs` L220–233

```csharp
            if (_hips)
            {
                var neutral = _animator.transform.rotation * _restHipsInAnimator;
                stabilize = Quaternion.Slerp(Quaternion.identity, neutral * Quaternion.Inverse(_hips.rotation), .85f);
            }
            var right = Quaternion.AngleAxis(yaw, basis.up) * basis.right;
            for (int i=0;i<_lookBones.Length;i++)
            {
                var bone=_lookBones[i];if(!bone)continue;
                _lookRest[i]=bone.localRotation;
                float wy=i==0?.30f:i==1?.45f:i==2?.12f:.13f;
                float wp=i==0?.12f:i==1?.24f:i==2?.23f:.36f;
                if (i == 0 || (i == 1 && !_lookBones[0])) bone.rotation = stabilize * bone.rotation;
                bone.rotation=Quaternion.AngleAxis(-pitch*wp,right)*Quaternion.AngleAxis(yaw*wy,basis.up)*bone.rotation;
```

**最小修复** — 给局内 `Hold` 烘一份 `Stand--Idle` 副本，只把 `Neck Tilt Left-Right` / `Head Tilt Left-Right` 校到中立，保留呼吸、Yaw/Pitch、持枪动作和现有遮罩。不直接关 Head 遮罩，否则会露出同样有偏斜的 `AnimeIdle`。若净化后 Mishty 仍明显侧倾，再单独量胸椎和头颈的叠加结果。

## 2. 第一人称走跑时手和枪晃得太大

**确切根因** — 实战不是独立袖套。`LocalGame.cs` L926–931 标记当前观看席，`AppearancePresenter.cs` L303–315、L364–366、L413–417 用 `_watch` 启用第一人称轨，却把**同一把世界枪和双手 IK**交给 `Pose(view:false)`。未开镜时锚到相机眼点，枪的动作位移和欧拉角按 **1×** 传入挂点，再由双手追握点。普通满速就是 `Sprint` 轨，Shift 实际是 `0.51×` 静步，蹲走为 `0.34×`。 [LocalGame.cs](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Match/LocalGame.cs) · [AppearancePresenter.cs](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/AppearancePresenter.cs) · [WeaponGripRig.cs L43–106](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs) · [KeyboardSeat.cs L54、L183](sandbox:/E:/project/AnimeCS/Assets/Scripts/Infrastructure/Input/KeyboardSeat.cs) · [SeatMovement.cs L78–80](sandbox:/E:/project/AnimeCS/Assets/Scripts/Core/Match/SeatMovement.cs) · [MatchRules.asset L20–21](sandbox:/E:/project/AnimeCS/Assets/Content/Data/MatchRules.asset)

| 驱动项 | 当前系数和生效位置 | 建议值，保留 33% 幅度 |
|---|---|---|
| `Run_Weapon` / `Sprint_Weapon` | `WeaponActionPose.cs` L82–83、L120–128、L150–151，按 `速度/RunSpeed` 在 `0 → .51 → 1` 混合 Idle、Run、Sprint。位移 `.53`、旋转 `.42`，开镜另乘 `.07`。`handlingMotion=1` 是全动作倍率 | 只对混合前 `run`、`sprint` 的 `body` / `angles` 各乘 `.33`。有效系数 **`.1749` / `.1386`**，Idle 不变 |
| Strafe Bank | `WeaponActionPose.cs` L26–29，侧速除以 `max(.1,RunSpeed)`，满侧速 `−2.2°`，指数跟随率 `13/s` | **`−2.2 → −.726°`**，保留跟随率 |
| 鼠标与相机 Sway | `WeaponActionPose.cs` L22–30，角速度增益 `.012`、每轴限 `±1.6°`、阻尼 `.072s`，位移 `.00625 m/°`、总限 `.01m`。`AppearancePresenter.cs` L313–315，开镜的 Sway/Bank 同乘 `.08` | 走跑问题先保留转向手感。若转向也要压，只给 `_lag` 的最终角度和位移贡献各乘一次 `.33`，上限变 `±.528°` / `3.3mm` |
| AFP 镜头 | `LocalGame.cs` L977、L981–996，仅接地，`2.5→5.6m/s` 在 Walk/CrouchWalk `.12` 与 Run `.18` 间混合，相位 `1→1.5Hz`，淡入 `clamp01(speed/2)`、镜倍率倒数，Z 限 `±.14°`、总限 `.24°`、跟随 `18/s` | 相机若也要降 67%，在 L994 钳制后、L996 平滑前 `target *= .33f`，总限等效 **`.0792°`**。不要再乘 `.12/.18` |

- **量级对比** — 当前银行样本乘 `.53/.42` 后，Run 峰值 **0.94cm / 0.40°**，Sprint **2.81cm / 6.69°**，Sprint 单轴滚转峰值 **4.79°**。角度数值为欧拉通道向量峰值。乘 `.33` 后分别约 **0.31cm / 0.13°**、**0.93cm / 2.21°**。AFP 站立 Walk/Run 平滑前峰值仅 `0.070° / 0.202°`，四轨 Z 都为零，AFP 不写周期位移。烘焙只把 `*_Weapon` 的相对首帧差写进枪轨，银行只插值。 [FpsPresentationBank.asset L50260、L50493、L59501、L59598](sandbox:/E:/project/AnimeCS/Assets/Resources/FpsPresentationBank.asset) · [FpsPresentationBake.cs L35–41、L154–197](sandbox:/E:/project/AnimeCS/Assets/Editor/FpsPresentationBake.cs) · [FpsPresentationBank.cs L22–29、L67–83](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/FpsPresentationBank.cs)
- **别混调的通道** — 贴墙可另加 `(.015,−.082,−.036)m` 和 `(21,−10,−9)°`，以 `9/s` 跟随，属于避障。开镜回到肩部锚点，肩高滤波为 `5/s`、补偿 `.65`。相机眼高也另有楼梯 `.045s`、蹲姿 `32/s`、落地 `−.012m` 按 `23/s` 衰减。它们不是步态幅度。 [AppearancePresenter.cs L333–342](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/AppearancePresenter.cs) · [WeaponGripRig.cs L43–57](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs) · [CharacterCamera.cs L42–72、L89](sandbox:/E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/CharacterCamera.cs)

**核心原文** — `WeaponActionPose.cs` L118–128

```csharp
                if (authored)
                {
                    float speed = seat.Motion.Velocity.magnitude / Mathf.Max(.1f, weapon.RunSpeed);
                    float step = Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Run), 1f);
                    var idle = bank.Sample(WeaponMotion.Idle, Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Idle), 1f));
                    var run = bank.Sample(WeaponMotion.Run, step);
                    var sprint = bank.Sample(WeaponMotion.Sprint, Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Sprint), 1f));
                    var gait = FpsPresentationBank.WeaponSample.Blend(idle, run, Mathf.InverseLerp(0f, .51f, speed));
                    gait = FpsPresentationBank.WeaponSample.Blend(gait, sprint, Mathf.InverseLerp(.51f, 1f, speed));
                    pose.Offset += gait.body * (.53f * steadiness);
                    pose.Angles += gait.angles * (.42f * steadiness);
```

**最小修复** — 先只压 Run/Sprint 和 Strafe Bank，不动静态枪位、射击、换弹、FOV 或 IK。枪轨和 Bank 目前没有接地判断，若要保留空中手感，新增的倍率只在接地时生效。

## 3. 角色网格拉扯、不自然

**确切根因**

- **重定向存在比例和骨链差异，但不是源 FBX 开了拉伸。** Terraformer 的 11 个 Humanoid 身体片段在各自 `.meta` L1186–1202 均为 `armStretch/legStretch/feetSpacing=0/0/0`，`armTwist/foreArmTwist/upperLegTwist/legTwist=1/0/1/0`，`hasTranslationDoF=1`。`Reload_Weapon` 是 Generic，不能当身体样本。Mishty 对应为 `.05/.05/0`、`.5/.5/.5/.5`、`0`。按序列化静止骨链计算，双上臂根距 **20.0 vs 31.0cm**、肩到腕链长 **35.7 vs 55.0cm**。Terraformer 映射 Chest/UpperChest，Mishty 有物理 Chest 却未映射，手又映射到 wrist-twist 节点。`CharacterRig.cs` L130、L228–233 会跳过缺失的胸骨，不重分它的 `.45` yaw / `.24` pitch。 [Stand--Idle.anim.fbx.meta L183–288、L1186–1202](sandbox:/E:/project/AnimeCS/Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Idle.anim.fbx.meta) · [Mishty.fbx.meta L241–322、L852–865、L1177–1211、L2847–2863](sandbox:/E:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx.meta)
- **28% 不是全身曲线缩放。** `FpsPresentationBake.cs` L217–235、L285–289、L299–327、L351–376 只处理六条侧向/斜向步态，每条用 Lily 采样 32 帧。先按 `FootLane = .193 + .086 × tanh((outward−.07)/.22)` 调脚踝横向目标，再对超过 `30°` 的大腿前摆削减 `.28 × 超出角度 × swing`，反向补膝并恢复踝朝向。只重写腿、脚和足部 IK 目标，**不写骨盆或肩臂**。它可能改变侧移时大腿和膝部蒙皮，但不能解释站立时的肩腋拉扯。现有烘焙只在 Lily/LilyMain 上检查踝距 `≥.08m` 和膝不交叉，没有检查 Mishty 蒙皮。 [FpsPresentationBake.cs](sandbox:/E:/project/AnimeCS/Assets/Editor/FpsPresentationBake.cs)
- **肩腋最直接的拉扯来自 `FitShoulder`。** 外部视角先转锁骨，最多 `13°`，再做三轮枪身与双握点共同回拉。未开镜第一人称走相机锚点，跳过这两步。两条路径仍会调用 `FitShoulder`，腕目标超过 **99% 臂长至少 1mm** 就把 **UpperArm 根**向目标平移，位移无上限。随后按固定肘极向量求双骨 IK，右 `(.67,−1,−.29)`、左 `(−.62,−1,−.24)`。双骨求解本身不缩放骨长，问题是它的起点已被挪动。Mishty 原始 FBX 每侧各有千余个控制点同时受对应上臂子树内外骨骼影响，移根会把形变直接传进肩臂交界。 [WeaponGripRig.cs L113–132、L231–234、L268–311](sandbox:/E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs) · [TwoBonePose.cs L56–82](sandbox:/E:/project/AnimeCS/Assets/StylizedCharacters/Runtime/TwoBonePose.cs) · [Mishty.fbx](sandbox:/E:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx)

**核心原文** — `WeaponGripRig.cs` L298–312

```csharp
            public void FitShoulder(Vector3 target)
            {
                var correction = ReachCorrection(target);
                if (correction.sqrMagnitude < .000001f) return;
                if (!_shoulderMoved) _shoulderBefore = Shoulder.localPosition;
                _shoulderMoved = true;
                Shoulder.position -= correction;
            }

            public void Solve(Vector3 target, Vector3 pole, Quaternion palm)
            {
                TwoBonePose.Solve(_space, Shoulder, _elbow, _hand,
                    _space.InverseTransformPoint(target), _space.InverseTransformVector(pole));
                TwoBonePose.SetRotation(_space, _hand, PalmInRig(palm) * Quaternion.Inverse(_palmBasis));
            }
```

**最小修复** — 先做同帧 IK 前后对照。若拉扯出现在 IK 后，优先把枪和两握点作为整体约束进 Mishty 的可达范围，给肘留弯曲余量，再取消全身模型上的无上限 `UpperArm` 平移。若 IK 前已变形，单独校验 Mishty 的 Chest 映射与 `Stand--Idle`，不要全批改导入参数或回退 28% 腿部烘焙。

**验证范围** — 无文件改动。仅用 `rg -n`、`Get-Content` 和 `python -B -` 读取源码、序列化资源与 FBX。未调用 Unity MCP、未启动 Unity、未运行编译或测试。截图帧的最终头部角度和实际 IK 超距量未做运行时测量。