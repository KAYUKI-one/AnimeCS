# AnimeCS｜六项实机 Bug 现状简报

本次只读核对了 C#、Shader、场景、材质和 FBX/glTF 原始数据。**仓库改动 0，未运行 Unity、测试或构建。** 下文把代码能直接证明的机制，与需要实机帧数据才能判定的主因分开。

## 【Bug 1】走跑时裙摆向两侧撑平

### 根因结论

**侧裙能被撑开的直接通路是碰撞投影，不是动画给裙骨打了横向抬升关键帧。** `SecondaryMotionSolver.Constrain` 把裙骨的碰撞摆角放宽到 `max(自由摆角 × 1.45, 28°)`。共享 Profile 的自由摆角为 `26°`，未按链长折减时碰撞可到 `37.7°`。即使长链已折减自由摆角，碰撞仍有 `28°` 下限。求解器同时执行骨盆最小径向距离，把正向上推力的 `22%` 改投到径向外侧，再按 `0.88 × weight` 投影。侧裙没有独立的外翻角限制。该约束在物理子步和渲染姿势投影中都执行。

| 排查点 | 代码和资产证据 |
|---|---|
| 裙骨识别 | `HumanoidSecondaryMotion.cs:196–239,393–477,536–561` 先按 `SpringCloth_` 等规则收骨，再按**末端位置**判 `IsSkirt`，不是按 `Skirt` 字样。当前 FBX 的合格前缀节点计数为 LilyMain `34` 发／`478` 布，其中 `203` 个为挂在 Spine 后代的 `SpringCloth_Skirt_`。Lily 是 `21` 发／`27` 布，九条 `SpringCloth_Spine_*` 链，同一模型还有 `DrapeStand/DrapeCrouch`。Suomi 是 `85` 发／`96` 布，`80` 个显式裙节点，例如 `Bone_Skirt_1_0_256 → SpringCloth_Skirt_2_0_280`。名称和计数来自 FBX 本体，不能用 `.fbx.meta` 的 Avatar 骨骼快照代替。 |
| 大腿、骨盆 | `HumanoidSecondaryMotion.cs:97–135,650–675` 普通胶囊轴从骨段 `12%` 到 `86%`，大腿半径为 `0.245 × 骨段长 + 0.0288 m`，整轴前移 `0.04 × 骨段长`。骨盆连左右髋点，后移髋宽的 `15%`，半径为 `0.45 × 髋宽 + 0.0264 m`。由 FBX BindPose 计算，LilyMain 大腿半径 `0.1282 m`、前移 `0.0162 m`、骨盆半径 `0.0978 m`，Lily 对应 `0.1378 / 0.0178 / 0.1043 m`，Suomi 为 `0.1274 / 0.0161 / 0.0924 m`。这些是原生尺寸，不是运行时碰撞日志。 |
| 手臂、手 | 上臂为 `0.22L + 0.0156 m`，三角肌为 `0.38L + 0.012 m`，前臂到手为 `0.14L`，**没有单独的手胶囊或手球**。裙骨起点在髋上方才选包含手臂的 `coatColliders`，否则只用下身组。LilyMain 原生姿势下，满足裙判定的显式裙节点中有 `50` 个起点高于髋，因而不能排除手臂对上段裙面的接触。 |
| 弹簧与抬升 | `Assets/Content/Data/SecondaryMotion.asset:15–34` 为 `120 Hz`、`6` 次迭代、淡入 `.14 s`、重力 `-1.35`，裙刚度 `205`、阻尼 `.38`、惯性 `.36`、角速度 `220°/s`、速度上限 `1.8`、半径系数 `.16`。`SecondaryMotionSolver.cs:146–181,285–295,406–435` 中，显式抬升只取大腿矢状面前摆，`4°` 起效、`42°` 饱和，前裙才有权重。每子步显式向上项最大 `0.012 × .05 = 0.0006 m`，不含髋倾斜和碰撞位移。相反，裙骨校准后的碰撞体半径最低仍保留 `78%`。 |
| 动画是否直接动裙 | `ArtSource/Blender/anime_showcase_motions.py:332–405,438–449,678–689` 给腿、臂和躯干写关键帧，走／跑外展手臂 `12° / 14°`。四个 FBX 走跑 Take **均无裙骨曲线**。导出时烘进的 donor 胸前布条曲线基本恒定，最大角度跨度约 `0.000015°`。腿和臂会移动运行时胶囊，但哪根胶囊先触发实机那一帧，静态数据不能判定。 |

还有一处独立、可证的分区错误。`lowerLegHeightLimit = hips.position.y * 0.56f` 使用**绝对世界 Y**，再与末端世界 Y 比较。用 LilyMain 原生髋高 `0.9752 m` 和 DustII 首个 T／CT 出生点 `+3.0964 / -3.1021 m` 代入，同一模型换出生点，换算回模型空间的阈值会从约 `-0.816 m` 变为 `1.911 m`。这不能解释零高程展台的外翻，但能解释局内同一衣装在不同高程走进不同的约束分支。`HumanoidSecondaryMotion.cs:269,409–446`，`Assets/Content/Data/Maps/DustII.asset:26–37`。

### 核心代码摘录

`Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs:435–455`

```csharp
                        var restTip = joint.DisplayedTip;
                        if (hips != null && restTip.y <= hips.position.y + 0.08f && restTip.y >= lowerLegHeightLimit)
                        {
                            joint.IsSkirt = true;
                            var localUp = hips.InverseTransformDirection(transform.up).normalized;
                            var localRadial = hips.InverseTransformPoint(restTip);
                            localRadial -= localUp * Vector3.Dot(localRadial, localUp);
                            float horizDist = localRadial.magnitude;
                            if (horizDist > 0.06f)
                            {
                                joint.Radial = _hipsRadial;
                                joint.MinRadialRadius = horizDist * (horizDist > 0.14f ? 0.87f : 0.78f);
                                joint.RestLocalRadialDir = localRadial / horizDist;
                            }

                            var horizWorldDir = Vector3.ProjectOnPlane(restTip - hips.position, transform.up).normalized;
                            float fwdDot = Vector3.Dot(horizWorldDir, transform.forward);
                            // Only gently lift the narrow front thigh panel; never flare side skirt panels horizontally.
                            joint.FrontSectorWeight = Mathf.Clamp01((fwdDot - 0.32f) / 0.58f);
                            float sideDot = Vector3.Dot(horizWorldDir, transform.right);
                            joint.LiftLegSide = sideDot < -0.22f ? (sbyte)1 : sideDot > 0.22f ? (sbyte)-1 : (sbyte)0;
```

`Assets/StylizedCharacters/Runtime/SecondaryMotionSolver.cs:464–470、527–539`

```csharp
            float swing = joint.Settings.swingDegrees;
            // Free inertial motion obeys the calm swing cap; active body-collider push-outs get extra angular headroom
            // (KawaiiPhysics pattern) so front skirts glide smoothly over kicking thighs during running instead of clipping!
            float collisionSwing = joint.IsSkirt ? Mathf.Max(swing * 1.45f, 28f) : Mathf.Max(swing * 1.25f, swing + 6f);
            Quaternion Limit(Quaternion target, float swingLimit) => Quaternion.RotateTowards(previous,
                Quaternion.RotateTowards(Quaternion.identity, target, swingLimit), maxTurn);
            var rotation = Limit(aim, swing);
```

```csharp
                if (hits == 0 || depth < 1e-10f || weight <= 0) break;
                float maxPushLen = Mathf.Sqrt(maxSingleSq) * 1.04f;
                var blendedPush = Vector3.ClampMagnitude(pushSum, maxPushLen);
                if (joint.IsSkirt && joint.Radial != null)
                {
                    float redirectedUp = Mathf.Max(0f, blendedPush.y) * 0.22f;
                    blendedPush += (joint.Radial.OutwardDirection(tip) - Vector3.up) * redirectedUp;
                }
                if (contactNormal.sqrMagnitude < 1e-6f && blendedPush.sqrMagnitude > 1e-10f)
                    contactNormal = blendedPush.normalized;
                // Damped 0.88x projection with collision swing headroom cleanly clears kicking thighs with zero bounce!
                rotation = Limit(Aim(inverse, localTip, tip + blendedPush * (0.88f * weight), rotation), collisionSwing);
                tip = frame.MultiplyPoint3x4(rotation * localTip);
```

### 影响范围/关联测试

收窄侧裙的活动范围时要保住前裙抬腿净空，并单独看 Lily 的 Drape、Suomi 的固定上段和 LilyMain 的长链。优先用 `HumanoidSecondaryMotionTests.MultiLayerSkirtPreservesRadialShellAndLiftsSmoothlyWithForwardLeg`，再定点比 LilyMain 走／跑时的侧裙方向、接触来源和不同出生高程的分类。

## 【Bug 2】开局卡顿一段时间后恢复

### 根因结论

**已证实的缺口是进场预热没有覆盖完整的实战首帧，不是十个角色模型必然同帧创建。** 本地 `EnterMatch` 为每个缺失的存活角色 `Present` 后让出一帧。随后 `_matchWarmup` 数的是 **4 次光追阴影仍然关闭的比赛相机渲染**，第四次结束才启用 DXR，它不是 RTAS 已完成四次构建的信号。此后只再让出两帧，没有等待首个实际 DXR 工作完成的条件。在线 `EnterOnline` 也逐帧创建可见角色，但遮罩退出前根本不等该计数。两条路径上的 `LocalGame.LateUpdate` 都在 `_preparing` 时提前返回，加载期没走正常的 `AlignWorldGun`、脚底 IK 和枪口更新。

| 卡顿时间点 | 已证实会发生的工作 |
|---|---|
| 装载地图／首次进场 | `LocalGame.cs:333–420,529–571` 异步加载地图、装入已烘焙 NavMesh，不在运行时烘焙。Player 下 `ImmutableMapMeshes.ReleaseCpuCopies:11–23` 以约 `3 ms` 为让帧预算执行 `UploadMeshData(true)`，单次调用本身不被切分。`MapLight` 切活跃场景，有探针时同步 `LightProbes.Tetrahedralize()` 一次。`DesktopGraphics.cs:79–91` 的 SVC 每批 `8` 个，Editor 不预热。`MatchShaders.shadervariants` 有 `81` 项，是 DX12 采集转换来的 SVC，不是 RTAS 或 GPU 状态就绪证明。 |
| 首次建立角色 | `AppearancePresenter.cs:111–140,179–211,423–438` 同一角色的一次创建包含模型实例化、组件扫描、材质槽、首人称身体和 projector。`HumanoidSecondaryMotion.Start` 建碰撞体、SpringBone 和逐关节接触数组，`BindGarmentNeighbors` 对关节作嵌套搜索。当前 LilyMain 原始 FBX 就有 `512` 个符合前缀和非叶条件的发／布节点。projector 在 `OnEnable` 注册，`CollectRenderers` 有一次性保护，不是每帧重新扫层级。 |
| DXR 开启后 | `UniversalRendererRenderGraph.cs:690–698` 每个受支持相机进入 RTAS 路径。自动模式下 `RayTracingSystem.cs:456–508` 执行 `Reset → Cull → Build`，`Reset` 复用对象但会 `ClearInstances()`。`MatchPresentation.ConfigureRayBias` 将空间剔除设为 `None`，场景与角色投影体均参加不同的实例筛选。**每帧重建路径是确定的，首帧或后续实际耗时不是。** |
| 每回合开始／15 秒买枪结束 | `LocalMatch.BeginRound` 不调 `MapLight` 或 shader 预热。它重置并出生全部席位，身体复用，换枪／换边／外观变化可在同一次 `Draw` 重建。冻结期仍跑 `50 Hz` 模拟，但 `ReadSeat:310–319` 不做敌情观察，Bot 也在购买分支提前返回。解冻后符合条件的 Bot 从 `_replan = 0` 首次集中 `CalculatePath`，随后按默认 `.70 s + seat ticks` 错开重算。`ArenaWorld.Observe:222–244` 同时开始运行，每席每 tick 缓存，`FirstHit` 仅当 `64` 项缓存打满才分配 `RaycastAll`。 |

所以，若卡在**进场遮罩退出前后**，代码把排查范围收敛到渲染首用、角色首次求值和探针。若总在**每回合解冻那一刻**，要先看 AI 视线查询和同步寻路，而不是追 `_matchWarmup`。仓库证据不足以给出“卡几秒”的唯一 CPU/GPU 主因。

### 核心代码摘录

`Assets/Scripts/Presentation/Match/LocalGame.cs:543–567`

```csharp
            for (int i = 0; i < _ports.Length; i++)
            {
                _ports[i] = _match.BindSeat(i);
                _drivers[i] = i == 0 ? _keyboard : mode==MatchMode.AimPractice ? new PracticeTarget(_match,_catalog.Map,i) : new ObjectiveBot(_catalog, seed ^ (i * 7919),_rules.bot);
                var view = _ports[i].Read();
                ShowLoadingOutfit(view.Side,i % LocalMatch.TeamSize,view.Health>0 ? view.OutfitId : null,view.Health<=0 ? "空席" : i==0 ? Account?.State?.id ?? "自己" : "BOT "+(i+1).ToString("00"));
                _loading.Progress(.63f + .23f*(i+1)/_ports.Length, "正在准备角色");
                if (view.Health<=0 || !_avatars[i].NeedsBody(view)) continue;
                _avatars[i].Present(view,i==0);
                yield return null;
            }
            _world.WarmFeedback();
            _preview.Hide(); InLobby=false;
            _lobbyHost.style.display=DisplayStyle.None; _hudHost.style.display=DisplayStyle.Flex;
            _keyboard.SyncRound(_ports[0].Read(),true); _keyboard.ResetPointer();
            _hud.StartMatch(_match,profile.current,mode==MatchMode.AimPractice,canRestart:true);
            ApplyAspect();MapLight(true);
            _time=0;
            _loading.Progress(.93f,"正在准备光影");
            // Submit the actual world, skin layouts, camera stack and complete DXR RTAS warmup behind the loading veil.
            Draw();
            int warmupGuard = 0;
            while (_matchWarmup > 0 && warmupGuard++ < 10) yield return null;
            yield return null;
            yield return null;
```

`Assets/Scripts/Presentation/Match/LocalGame.cs:261–267`

```csharp
        private void OnMatchCameraRendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !_matchVolume.enabled) return;
            bool supported = MatchPresentation.SupportsRayShadows;
            if (_matchRaySupported != supported) ResetMatchShadows(supported);
            else if (MatchPresentation.FinishedRayWarmup(camera, _camera, ref _matchWarmup)) SetMatchShadowMode(true);
        }
```

### 影响范围/关联测试

定向取一次冷进场、一次同图再开和一次 `Buy → Contest`，分别标记遮罩、首次 DXR、`RaytracingBuildAccelerationStructure`、探针、`HumanoidSecondaryMotion.Start` 和首次 `CalculatePath`。注意本地已有 `_discardFrameTime`，仍允许最多 `8` 个 `20 ms` tick 追帧，迟到帧有可能放大尖峰，但它不是无限补步。

## 【Bug 3】持枪走跑时上半身左右摇摆

### 根因结论

**局内上半身没有稳定在独立的瞄准参考系。** 侧移仍播放前／后步态，`LocomotionPose` 把移动偏角变成整个角色根节点的航向，目标最多 `±55°`，以 `360°/s` 追随。`CharacterRig.Look` 再将瞄准反扭分给 Spine／Chest／Neck／Head，权重是 `.17/.33/.18/.32`，并左乘到当帧姿势。以稳定右横移 `55°` 为例，仅累积到 Chest 的反扭约 `27.5°`，胸肩仍随身体相对准星偏约 `27.5°`。最后 `WeaponGripRig.Pose` 虽锁定枪的瞄准旋转，**枪的位置**仍取当前双肩均值或右肩，双手 IK 随之移动。原地转身另有 `48°` 阈值、`.29 s` 转身和 `.43` 的迈步输入。走直线且瞄准与速度同向时 `lead = 0`，不能把该场景下所有摇摆也归给 `HipLead`。

| `Assets/Content/Art/Characters/Locomotion.controller` | 实际动画 |
|---|---|
| `Base Layer` | 无 AvatarMask，`Ground` 的 `Crouch` 树在 `0/1` 混合站姿／蹲姿。站姿 `Forward=-1/-0.51/0/.51/1` 为倒播 Walk `-1.55×/-1×`、`AnimeIdle`、Walk、Run。Walk／Run 内层 `Style=0/1` 选女性／Neutral，Rover 为 `1`，其余为 `0`。蹲姿 `-.34/0/.34` 为 `DuckBack/DuckIdle/DuckForward`。`Direction.x` 始终为 `0`，不会为横移选一段独立的横移动画。 |
| `Base Layer` 的空中和落地 | `AirTurn=-1/0/1` 为 `AirLeft`、`Vertical` 子树、`AirRight`，子树 `-1/1` 为 `Fall/Rise`。`Land` 用 Rover FBX 的 `Land`。`HumanoidLocomotion.cs:19–58` 用 `.085/.045/.095 s` 跨入 Air／Land／Ground。 |
| `Upper Body` | Override、权重 `1`、无 IK Pass，唯一状态 `Hold` 取 Rover FBX 的 `Idle`，**不是缺少上身遮罩**。`UpperBody.mask:9–11` 与 `LocalBodyBake.cs:38–52` 只开 Body、Head、双臂和手指，关闭 Root、腿和脚 IK。FBX 原始 `Idle` 的躯干旋转键是常值。它覆盖上身动画，但不能覆盖 Animator 之后的根朝向、Look 和持枪 IK。 |

`AnimeShowcaseMotions.fbx` 的原始骨局部 `Lcl Rotation` 键值峰峰差如下，单位为度，顺序 X/Y/Z。**这是进入混合前的数据，不等于局内最终骨角。** Blender 脚本 `:291–318` 保留髋横向漂移，只把 Hips 朝单位四元数混合 `0.85–0.90`，Spine／Chest 仍从捕捉基向量重建。

| Take | Hips | Spine | Chest |
|---|---:|---:|---:|
| AnimeWalk | 6.0 / 11.4 / 9.2 | 2.3 / 7.6 / 7.2 | 5.9 / 9.7 / 12.9 |
| AnimeRun | 9.7 / 16.2 / 15.3 | 4.0 / 14.8 / 16.8 | 9.4 / 28.9 / 15.1 |
| AnimeWalkNeutral | 4.1 / 8.3 / 16.8 | 1.2 / 4.9 / 7.2 | 3.1 / 10.8 / 9.9 |
| AnimeRunNeutral | 10.1 / 10.4 / 17.2 | 4.0 / 11.2 / 12.4 | 7.5 / 21.9 / 14.1 |

执行顺序是 `BeforeAnimation` 恢复上帧修正 → Animator 求值 → `AlignWorldGun` 内 `RelaxStance → Look → 身形／脚底 → Flinch → Grip` → 二级物理。`UprightStance.Apply:21–33` 只沿姿态基准上移 Hips，最多 `.063 m × weight`，再解双腿，不写上身左右旋转。展台用 `AnimeShowcase`，没有这段持枪和反扭链。`LocalGame.cs:597–615,670–671`，`AppearancePresenter.cs:305–358`，`RenderReviewStage.cs:469–503`。

### 核心代码摘录

`Assets/Scripts/Presentation/Characters/LocomotionPose.cs:36–44、60–65`

```csharp
                float lead = 0;
                if (moving && motion.Grounded)
                {
                    float heading = Mathf.Atan2(motion.Velocity.x, motion.Velocity.y) * Mathf.Rad2Deg;
                    float relative = Mathf.DeltaAngle(seat.Yaw, heading), abs = Mathf.Abs(relative);
                    if (_backward ? abs < 70f : abs > 110f) _backward = !_backward;
                    lead = Mathf.Clamp(_backward ? Mathf.DeltaAngle(180f, relative) : relative, -HipLead, HipLead);
                }
                BodyYaw = Mathf.MoveTowardsAngle(BodyYaw, seat.Yaw + lead, dt * 360f);
```

```csharp
            Twist = Mathf.Clamp(Mathf.DeltaAngle(BodyYaw, seat.Yaw), -65, 65);
            float pace = Mathf.Clamp01(motion.Velocity.magnitude / Mathf.Max(.1f, speed));
            var target = new Vector2(0, moving ? (_backward ? -pace : pace) : 0);
            // In-place pivots take a short forward step instead of blending a sideways clip.
            target.y += Mathf.Abs(step) * Mathf.Lerp(1,.65f,motion.Crouch);
            Direction = Vector2.Lerp(Direction, target, 1f - Mathf.Exp(-dt * 16f));
```

`Assets/Scripts/Presentation/Characters/CharacterRig.cs:207–216`

```csharp
            yaw=Mathf.Clamp(yaw,-58,58);pitch=Mathf.Clamp(pitch,-82,82);
            for (int i=0;i<_lookBones.Length;i++)
            {
                var bone=_lookBones[i];if(!bone)continue;
                _lookRest[i]=bone.localRotation;
                float wy=i==0?.17f:i==1?.33f:i==2?.18f:.32f;
                float wp=i==0?.12f:i==1?.24f:i==2?.23f:.36f;
                var right=Quaternion.AngleAxis(yaw,basis.up)*basis.right;
                bone.rotation=Quaternion.AngleAxis(-pitch*wp,right)*Quaternion.AngleAxis(yaw*wy,basis.up)*bone.rotation;
            }
```

`Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:48–59`

```csharp
            var contact = view
                ? body.TransformPoint(new Vector3(pistol ? .185f : .264f, pistol ? -.194f : -.233f, pistol ? .39f : .320f))
                : (_right.Shoulder.position + _left.Shoulder.position) * .5f +
                  body.right * (pistol ? .045f : .098f) - body.up * (pistol ? .105f : .14f) +
                  aim * Vector3.forward * (pistol ? .375f : .22f);
            if (!view && weapon.ShoulderPad.sqrMagnitude > .0001f)
                contact = _right.Shoulder.position - body.right*.020f - body.up*.062f + body.forward*.095f
                    + rotation*(weapon.Grip-weapon.ShoulderPad);
            if (!view) contact -= body.up * WorldGripDrop;
            if (localEyes) contact += body.up * .082f + body.right * .067f;
            contact += (view ? body.rotation : aim) * (weapon.Offset(view) + action.Offset);
            mount.SetPositionAndRotation(contact - rotation * weapon.Grip, rotation);
```

### 影响范围/关联测试

`MovementAndRigTests` 已覆盖遮罩结构与 48° 转身，未测**最终**胸肩和枪口波形。定向比较直走、固定瞄准横移、左右横移换向，分别采 Animator 后与 Grip 后的胸肩／枪口。验收时保住腿不交叉、枪托贴肩、换弹脱手和第一人称准星一致性。

## 【Bug 4】第三人称下角色前方墙面出现大亮斑

### 根因结论

**切第三人称会打开本席的无阴影点光，而 DustII 墙面直接把它当普通附加光。** `LocalGame.Draw:748–762` 传的是 `watch = watched.Seat == i && !orbit`。第三人称绕本席时 `watch=false`，`PlaceRimLight` 开灯。每个显示中的未观察角色也会开灯，满员时路径允许从第一人称的 **9** 盏变为第三人称的 **10** 盏。灯从相机视角落在角色后方 `1.9 m`、侧偏 `1.6 m`、脚上 `2.25 m`，范围 `6 m`、强度 `1.8`、不投影。没有给这盏灯设角色专用 culling mask，附加灯数据的 `renderingLayers` 默认 `1`。

实际资源链可追到 `DustII.unity:3535 → DustII.prefab:12567,15339 → SurfaceMaterials/dust_arch_01_color_7464614225760861822.mat:11 → PaintedMasonry.shader:42 → LayeredSurface.shader:84–100,171`。墙面是 `UniversalForwardOnly`，用 URP 的 `Light` 数据和 `SoftDirectLight`，只检查 Rendering Layer、灯色、距离／阴影衰减，**不读 Danbaidong 的 `baseContribution`**。角色的 `PBRToonFace.shader:567–569` 才分别用 `baseContribution` 与 `rimContribution`。因此 `baseContribution=0` 对脸的直接漫反射有效，对该墙材质无效。

`LocalMatch.unity` 与 DustII 的显式灯是方向光，五个角色 FBX 无 `Light` 节点，`AppearancePresenter.MakeFlash` 是渲染几何而非附加 `Light`。当前代码已经有一条完整的亮斑成因链，但没有截图坐标，不能把用户所见的那面墙精确指定为某个 Renderer。

### 核心代码摘录

`Assets/Scripts/Presentation/Characters/AppearancePresenter.cs:226–254`

```csharp
        private static Light MakeRimLight(Transform parent)
        {
            var lamp = new GameObject("角色轮廓光").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.type = LightType.Point;
            lamp.range = 6f;
            lamp.intensity = 1.8f;
            lamp.color = new Color(.86f, .92f, 1f);
            lamp.shadows = LightShadows.None;
            var data = lamp.GetUniversalAdditionalLightData();
            data.shapeRadius = .35f;
            data.baseContribution = 0f;
            data.rimContribution = 1f;
            data.outlineContribution = .25f;
            return lamp;
        }

        private void PlaceRimLight()
        {
            if (!_rimLight) return;
            bool show = !_watch && _camera;
            if (_rimLight.enabled != show) _rimLight.enabled = show;
            if (!show) return;
            var pivot = _third.transform.position;
            var away = pivot - _camera.position; away.y = 0;
            if (away.sqrMagnitude < 1e-4f) away = _third.transform.forward;
            away.Normalize();
            var side = Vector3.Cross(Vector3.up, away);
            _rimLight.transform.position = pivot + away * 1.9f - side * 1.6f + Vector3.up * 2.25f;
```

`Assets/SoftEnvironment/SoftLighting.hlsl:68–75`

```hlsl
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao);
        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(light.layerMask, layers))
        #endif
            color += SoftDirectLight(light, inputData, surface, true);
    LIGHT_LOOP_END
```

### 影响范围/关联测试

不只影响第三人称，也影响第一人称镜头里的队友、敌人周边墙面。用同一墙面、固定曝光、相同机位对比本席视角切换和单灯启停。若做灯层隔离，要同时确认 Painted Masonry、普通 Lit、角色材质和 `MainLightShadows` 分层仍各取所需。Bug 6 的脸部修复不依赖保留或增加这些点光。

## 【Bug 5】局内角色比例与展台不一致

### 根因结论

**展台保留 1:1 模型，局内有两次统一眼平面的全身等比缩放。** `StandingEyes > 0` 在创建时先算 `clamp(1.62 / StandingEyes, .9, 1.12)`。填 `0` 只让初始值为 `1`，并不退出后续拟合。角色落地、蹲量 `<.02`、`_feetWeight > .85` 时（按现式约为速度 `<.327 m/s`），`AlignWorldGun` 以每秒 `.3` 的缩放变化速率逐帧校准。完全站定时，`.035 m` 的 `GroundSkin` 令公式分子为 `1.655 m`。离开站定条件后保留已拟合的 scale。它不是各轴拉伸，也不能推出实机中 Mishty 顶点一定和 Rover 一样高。

| 角色 | FBX 原生网格高 | 原生脸点 Y／双眼骨平均 Y | `CharacterDefinition._standingEyes` | 入局初始 scale |
|---|---:|---:|---:|---:|
| Rover | 1.760 m | `1.6127911`／无映射眼骨 | `1.5023283` | `1.0783262` |
| Lily | 1.760 m | `1.5822799`／无映射眼骨 | `1.5822805` | `1.0238387` |
| LilyMain | 1.640 m | `1.4729348`／约 `1.47495` | `0` | `1.0000000` |
| Mishty | 1.640 m | `1.4566916`／约 `1.45664` | `0` | `1.0000000` |
| Suomi | 1.640 m | `1.4659154`／约 `1.46520` | `0` | `1.0000000` |

数据来自 `Assets/Content/Data/Characters/{角色}.asset:20,31–34`、对应 FBX 的 `Vertices/BindPose` 和相邻的 `*Face.txt:1`。网格高是静态脚底至最高顶点，含头发等造型。`CastEyeCalibration.cs:18–37` 以 `Idle` 求值后的脸点减最低脚底写入 `StandingEyes`，并非复制 `Face.txt` 的 Y，故 Rover 的两列不能交换使用。前三位短模的实际情况是 LilyMain／Mishty／Suomi 的 `_faceAnchor` 均为零，`CharacterRig.cs:125–134` 回退为双眼骨均值。五位 `_combatHeadScale` 都是 `1.025`，当前拟合路径没有读这个字段。

| 镜头 | 垂直 FOV、距离与投影 |
|---|---|
| Render Review | 透视 `34°`，全身 `3.26 m`、近景 `1.18 m`、滚轮 `.58–7.5 m`。全身焦点 `Y=.88 m`，近景看 `FaceCenter.y-.10`，Near 为 `clamp(distance × .06, .045, .22)`，Far `35 m`。`RenderReviewStage.cs:72–85,449–515`。 |
| 局内第一人称 | `LocalMatch.unity:394–429` 为非正交、隐式透视、垂直 `60°`，原始 Near/Far `.04/180`。运行时 Near `.05`，日光初始化 Far 提到至少 `4500`。相机处于模拟眼点，向前最多 `.08 m`，有碰撞限制。倍率大于 1 时以 `2atan(tan(60°/2)/倍率)` 收窄。`CharacterCamera.cs:35–62`，`LocalGame.cs:322,440–442,770–784`。 |
| 局内第三人称 | 同一透视相机，去除瞄准倍率，仍为 `60°`。默认 `2.7 m`，滚轮 `.60–6.5 m`，焦点是模拟眼点下 `.43 m`，球扫可把实际距离再缩短。局内宽高比还可覆写 `4:3` 或 `16:9`。`CharacterCamera.cs:19–45`，`LocalGame.cs:104–114,775–784`。 |

**地图抽样未显示必须把角色拉高的几何约束。** DustII prefab 对主图可视与碰撞网格用原生比例，`16×` 是远景 Horizon。`DustII.gltf` 的门体／门框顶点样本，`POSITION accessor 1628/1856` 高度分别为 `2.692 / 3.251 m`，这是模型高度，不是门净空。用 `DustIISolid.gltf/.bin` 做静态三角求交，拱口 `(-37.39, 41.20)` 的地面／上方首个面是 `0.05513 / 3.07001 m`，净空 `3.01488 m`。首个 CT 出生点上方抽样净空 `4.52975 m`。对照当前 `1.78 m` 站姿胶囊和五位 `1.64–1.76 m` 原生网格，**视觉回归 1:1 不需要先重缩地图或改碰撞**。点测不代表全图门洞都已扫过。碰撞和 NavMesh 的尺度来源分别是 `DustDemoImport.cs:40–71` 的原比例网格和 `agentHeight=1.72 / agentRadius=.42 m`。

### 核心代码摘录

`Assets/Scripts/Presentation/Characters/AppearancePresenter.cs:185–190、336–348`

```csharp
                var character = outfit != null && outfit.Character != null ? outfit.Character : _catalog.Character;
                _stature=new GameObject("角色身形").transform; _stature.SetParent(_third.transform,false);
                // Uniform only: anisotropic stature fitting stretched short characters thin compared with Render Review.
                _statureScale=character.StandingEyes>0 ? Mathf.Clamp(SeatMovement.EyeHeight(0)/character.StandingEyes,StatureMin,StatureMax) : 1f;
                _stature.localScale=Vector3.one*_statureScale;
                var body=AddVisual(character.Model,_stature,Vector3.zero);
```

```csharp
                if (_rig.Head && _stature)
                {
                    float scale=_statureScale;
                    float origin=_stature.position.y;
                    float eye=(_rig.FaceCenter.y-origin)/scale;
                    float sole=(_rig.LowestSole(origin)-origin)/scale*_feetWeight;
                    float floor=-_actor.GroundSkin*_feetWeight;
                    // Calibrate a single uniform size from the settled standing pose only; refitting every
                    // frame pumped the body with the walk-cycle head bob and squashed crouches.
                    if (_standingFit && eye-sole>.20f)
                        _statureScale=Mathf.MoveTowards(scale,Mathf.Clamp((_stanceEyes-floor)/(eye-sole),StatureMin,StatureMax),Time.deltaTime*.3f);
                    _stature.localScale=Vector3.one*_statureScale;
                    _stature.localPosition=Vector3.up*(floor-sole*_statureScale);
```

`Assets/Scripts/Infrastructure/Physics/ArenaPawn.cs:71–79`

```csharp
        private void SetHeight(float value)
        {
            _body.height = value;
            _body.center = Vector3.up * (value * .5f);
            float eyes=SeatMovement.EyeHeight(_crouch);
            _hitbox.height=eyes-.074f;
            _hitbox.center=Vector3.up*(_hitbox.height*.5f);
            _headHitbox.center=new Vector3(0,eyes+.006f,Mathf.Lerp(.03f,.10f,_crouch));
        }
```

### 影响范围/关联测试

只取消视觉拟合时，站／蹲眼高仍是 `1.62/1.16 m`，运动胶囊仍是 `1.78/1.32 m`、半径 `.32 m`，独立命中胶囊半径 `.285 m`、头球半径 `.145 m`。风险是短角色的可见头部、枪托、枪口与这套统一判定不再天然重合。若连游戏眼高一起改，会影响 `ArenaPawn.Eye/CanRise`、`ArenaWorld.Observe/TraceAt` 和历史命中盒、相机遮挡、首人称持枪偏移和枪口反馈。关联 `PracticeAndOpticsTests.BothFactionsShareTheEyePlaneAndFlashFollowsTheWorldWeapon`、`PawnMovementTests.CameraHeightClearsACoveredMuzzleInBothStances`。

## 【Bug 6】Rover 局内脸部发闷、发橙，质感低于展台

### 根因结论

**最直接的两个差异是主光输入和环境 SH，画面采样是第三个可证的质感差异。** 两边用的是同一套角色材质和 Danbaidong Renderer。Rover 真正的脸材质是 `Rover_T02.mat → PBRToonFace.shader`，不是眼睛的 `Rover_T01`，也不是裸露身体皮肤的 `Rover_Skin`。该脸 Shader 在顶点阶段用主光与脸前／右轴的点积决定 SDF 的采样方向与阈值，像素阶段再使用主光色、`_FaceFormWeight=.46` 和材质色阶。DustII 暖色太阳、固定方位和更暗的下半球 SH，确实给同一个脸材质送了不同输入。

**不能把 Rover 脸的发闷直接归给 DXR 或关闭散射。** 当前 `Rover_T02.mat:16,373,393,586,612` 是 `FS_Mesh`、刘海权重 `.5`、`_SceneShadowWeight=0`。脸的 `shadowScene` 因此为 `1`，该材质的脸部 Ramp 不由场景阴影值压暗。它仍受脸 SDF、刘海标记、主光色和 SH 影响。DXR／散射可改变其它材质和背景，应单独验证，不宜当这个脸材质的头号修复项。

| 项目 | Render Review 默认棚拍 | LocalGame／DustII 实际路径 |
|---|---|---|
| Volume 与后处理 | Review 层全局环境 Volume，加优先级 `10` 的 `RenderReviewVolume` 实例。Gran Turismo、曝光 `0`、对比度 `0`、饱和 `6`。Danbaidong Bloom，阈值 `.75`、强度 `.52`、scatter `.58`、高质量过滤。 | Default 层 `SunlitStreet` 优先级 `10`，其资产为 ACES、曝光 `+.3`、Bloom `1.35/.065`。**开启对局后优先级 `20` 的 Review Profile 覆盖这些同名字段**，故当前实际为与左列相同的基准值，除非用户在 Review 单独调参。两场景及 DustII 活动 prefab 未见另一只启用的场景 Volume。共用的 `Assets/DefaultVolumeProfile.asset` 未给 AO/RT AO、SSR、GI、景深等提供生效的差异覆盖。`LocalGame.cs:220–227,269–301`。 |
| 天光与环境反射 | `GradientSky` 曝光 `-.52`，上／中／下为 `(.64,.78,.87) / (.87,.84,.78) / (.67,.63,.58)`。`RenderSettings` Flat `(.36,.37,.39)`，无传统 Skybox、雾或场景反射球。Review 日光预设另为 `-.48`，不是 DustII 的天光。 | `GradientSky` 曝光 `-.82`，上／中／下为 `(.48,.65,.88) / (.84,.82,.78) / (.44,.41,.38)`。地图另有 `HighClouds`、Trilight、Exp² 雾 `.004`、Skybox 默认反射强度 `1`，两只 `128` HDR 烘焙反射球和 LightingData。**脸部间接光采样的是管线生成的 `_AmbientProbeData`**，不能拿 `RenderSettings.ambient*` 或反射球值替代。`SandstoneDaylight.asset:15–25`，`DustII.unity:14–40,96–97,140–171,3681–3712`。 |
| 主方向光 | RGB `(1,.985,.965)`、强度 `1.52`、俯仰／方位 `30°/146°`，可在 UI 偏移。日光预设 `1.68`、`34°/212°`。`angularDiameter=2.2°`，Soft，`shadowStrength` 未覆写，`customShadowLayers=true`，投影层 `2`、受光层 `1`。 | 地图 `Bake sunlight` 取代 LocalMatch 备用太阳。RGB `(1,.921,.803)`、强度 `1.57`、`50°/317°`，运行时保留场景旋转。`angularDiameter` 未序列化／重设，沿用包内默认 `.5°`。Soft，`shadowStrength=.76`，`customShadowLayers=false`，投影／受光层均 `1`。`DustII.unity:3554–3662`，`DaylightPalette.cs:31–48`，`UniversalAdditionalLightData.cs:195–203`。 |
| Renderer 分层与 PerObjectShadow | 角色 GameObject 全树在 Review 层，场景地台等 Renderer 按需设 mask `3/1`。角色未强写 `renderingLayerMask`。Projector `farPlaneScale=4`，激活后显式收集。DXR 重置窗内 projector 也关闭，启用 DXR 后继续关闭。 | 角色 Renderer 物体设 GameObject Layer `29`，首人称原身可进 Hidden 层，复制件继承源 `renderingLayerMask`。同样不强写角色 mask。Projector `farPlaneScale=4`，raster 启用、DXR 关闭。两边 `CollectRenderers` 对投影 Renderer 清除资产排除位 `2`，保留其它位。不要将 GameObject Layer `29` 当成 Renderer mask。`AppearancePresenter.cs:105–140`，`FirstPersonVisibility.cs:43–81,127–132`，`PerObjectShadowProjector.cs:140–180`。 |
| DXR 与阴影散射 | 支持 DXR 时四次相机渲染后打开，测试层为 `1 << ReviewLayer`。基准 Scatter 是 `SubSurface`，RGB `.28/.10/.08`。 | 同样四帧、character mask 是 `1 << 29`，地图几何进入场景阴影组。显式把 Scatter 改为 `None`。同一 `MatchPresentation` 使用偏置 `.006/.030`、方向半影 `.035`、角色法线偏移 `.006`、halfDir `.65` 和降噪。Scatter 走独立的 Deferred 纹理链，不能当成 Rover `PBRToonFace` 的直接输入。`RenderReviewStage.cs:406–441`，`LocalGame.cs:247–294`，`MatchPresentation.cs:15–37`。 |
| 相机、AA、HDR、RenderScale | `Renderer Index=-1 → 0`，SMAA High，Post 开，VolumeMask 为 Review 层。相同 HDR 管线，输出为 `R8G8B8A8_SRGB` RT，默认请求 `2×` 超采样，由 `2880×1800` 与 `450 万` 内部像素预算限制。禁 MSAA。 | `Renderer Index=-1 → 0`，序列化 AA 为 None，运行时启用 Post，VolumeMask 为 Default `1`。相机 HDR 开，直接输出屏幕，未像 Review 一样建超采样 RT。虽然场景允许 MSAA，默认 Deferred Renderer 禁 MSAA。共享 PC 管线默认 RenderScale `1.0`，Low `0.85`，本机设置可改两边共有的管线值。`LocalMatch.unity:414–489`，`RenderReviewStage.cs:72–85,392–404,519–541`，`DesktopGraphics.cs:37–73`。 |
| 描边、Rim 与脸轴 | 描边默认 `.20×`，`_DirectRimFrontCol/BackCol` 支持实例级调参。棚拍有自己的 Fill 与 Rim，Fill 漫反射权重 `.09`。 | 描边也为 `.20×`。友军提示改实例 `_RimColor`，另有 Bug 4 的点光。两边由同一 `CharacterFaceLighting` 更新 `_FaceFrontDirWS`、`_FaceRightDirWS`、`_HeadCenterWS` 和矩阵。这些是材质属性块，不是查到的全局描边／Rim 常量差。`RenderReviewStage.cs:119–130,360–383`，`AppearancePresenter.cs:89–135`，`CharacterFaceLighting.cs:54–65`。 |

### 核心代码摘录

`Assets/Scripts/Presentation/Match/LocalGame.cs:276–294`

```csharp
                _matchVolume = volumeRoot.AddComponent<Volume>();
                _matchVolume.enabled = false;
                _matchVolume.isGlobal = true;
                _matchVolume.priority = 20;
                _matchVolume.sharedProfile = _presentation.renderReviewGrade;
                _matchProfile = _matchVolume.profile;
                _matchProfile.TryGet(out _matchShadows);
                if (_matchShadows) _matchShadows.shadowScatterMode.Override(ShadowScatterMode.None);
                // Provide bright outdoor DanbaidongRP SkySystem SH so shadow-side anime faces match Render Review clarity.
                if (!_matchProfile.TryGet<VisualSky>(out var visualSky)) visualSky = _matchProfile.Add<VisualSky>(true);
                visualSky.skyType.Override(SkyType.Gradient);
                if (!_matchProfile.TryGet<GradientSky>(out var gradientSky)) gradientSky = _matchProfile.Add<GradientSky>(true);
                gradientSky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
                gradientSky.exposure.Override(-0.82f);
                gradientSky.top.Override(new Color(.48f, .65f, .88f));
                gradientSky.middle.Override(new Color(.84f, .82f, .78f));
                gradientSky.bottom.Override(new Color(.44f, .41f, .38f));
                MatchPresentation.ConfigureRayBias(_matchProfile);
                _camera.depthTextureMode |= DepthTextureMode.Depth | DepthTextureMode.MotionVectors;
```

`Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs:327–339`

```csharp
            RenderSettings.ambientLight = day ? new Color(.34f, .38f, .46f) : rim ? new Color(.24f, .27f, .37f) : new Color(.36f, .37f, .39f);
            _sky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
            _sky.exposure.Override(day ? -.48f : rim ? -.95f : -.52f);
            _sky.top.Override(day ? new Color(.53f, .69f, .91f) : rim ? new Color(.34f, .45f, .68f) : new Color(.64f, .78f, .87f));
            _sky.middle.Override(day ? new Color(.79f, .82f, .86f) : rim ? new Color(.54f, .49f, .65f) : new Color(.87f, .84f, .78f));
            _sky.bottom.Override(day ? new Color(.51f, .56f, .63f) : rim ? new Color(.37f, .38f, .49f) : new Color(.67f, .63f, .58f));
            _key.color = rim ? new Color(.98f, .95f, 1f) : new Color(1f, .985f, .965f);
            _key.intensity = day ? 1.68f : rim ? 1.28f : 1.52f;
            // Classic 3/4 portrait Rembrandt key angles (Studio 146° front-left, Daylight 212° front-right, Rim 72° dramatic side-back):
            // sculpts 3D facial planes & wraps hair crown smoothly without side-slicing the top of the head!
            _presetYaw = rim ? 72f : day ? 212f : 146f;
            _presetPitch = rim ? 30f : day ? 34f : 30f;
            UpdateKeyDirection();
```

`Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToon.hlsl:136–142`

```hlsl
void EvaluateIndirectDiffuse(inout IndirectLighting lighting, float3 diffuseColor, float3 normalWS, float upDirScale, float4 selfEnvColor, float envColorLerp, float diffuseFGD)
{
    float3 SHNormal = lerp(normalWS, float3(0,1,0), upDirScale);
    float3 SHColor = SampleSH9(_AmbientProbeData, SHNormal);
    SHColor = lerp(SHColor, selfEnvColor.rgb, envColorLerp);  
    lighting.diffuse += diffuseFGD * SHColor * diffuseColor;
}
```

### 影响范围/关联测试

工单宜先固定 Rover 朝向、脸在画面中的尺寸、曝光和采样，分别对齐**主光相对脸的方向／颜色**与**天光 SH**，再单独切换 raster／DXR。这样能区分 SDF 转面、阴影侧色相、边缘采样三类问题，不需要加曝光或挂补光。`RenderReviewTests.ReviewOpensOfflineAndKeepsItsCameraAndRigInsideTheStudio` 可守住隔离，`RenderReviewCaptureTests.VerifyDx12RayTracingStability` 可守住 DXR，二者都不能替代同机位的 DustII 脸部对照。