# AnimeCS v21 现状简报与核心代码原文摘录

本会话的文件系统只读，`Design/Handoff/CODEX_SCOUT_V21.md` 仍是原有的 **0 字节**文件。以下是可直接另存为该文件的完整 Markdown 正文。未改动仓库、场景或 Unity GUI。

验证只读执行了 `rg -n`、`git --no-optional-locks status --short`、`python -B -`（解析 FBX 动画和骨骼数据）及 PNG 像素读取。Unity MCP 连通，当前是 `BroadcastStation.unity` 的 Edit Mode，没有大厅或对局相机和 Volume。编辑器内 `execute_code` 被审批策略拦截，未切换场景或进入 Play Mode。未运行编译、Unity 测试或构建。下文区分了**源码可证的机制**与**仍需实机采样确认的触发帧**。

## 【Issue 1】Suomi 静止站立时右膝、右小腿偶发扭动

### 确切根因

**双骨 IK 限制了腿能伸多长，却没有稳定膝盖朝哪边弯。** `GroundedFeet` 和 `UprightStance` 都取当帧的 `膝 − 髋` 向量做 pole。`TwoBonePose` 把它投影到垂直于髋踝轴的平面。腿接近伸直时，这个投影很短，目标稍微越过大腿方向就能使投影反号。两位调用者传入的 pole 本来就是 `upper`，所以求解器第一次回退只是重算同一个投影。第二次回退才切到固定坐标轴，但没有保留上一帧弯曲平面，也没有在分支间过渡。`0.0001` 的长度余量挡住除零，挡不住翻面。以 Suomi 的段长代入，即使在最大伸展限位，两种相反弯向的膝点仍相隔约 **12.6 mm**。

**站姿和贴地会在同一帧连续改解同一条腿。** 对局 `Update` 先恢复上帧脚 IK 和站姿，再交给 Animator。`LateUpdate` 的顺序是 `RelaxStance → Look → LowestSole 根平移 → FitGround`。站定时 `_feetWeight≈1`、`_stanceWeight≈1`。站姿先在尚未更新本帧 `_stature.localPosition` 的位置探地，取两脚中较大的地面落差留作余量。它最多抬髋 `63 mm`，并把脚解回原踝位。然后 `LowestSole` 取左右脚与脚趾四个锚点的最小 Y 写根偏移，`FitGround` 再从移位后的脚底探地、重算踝目标和 pole。`UprightStance` 有 `.991 × 段长和` 的伸展保护，并非每帧都抬髋。**第二次求解不继承这份保护**，可以把腿推到公共求解器的 `段长和 − 0.1 mm` 附近。`LowestSole` 的最小值切换本身不等于高度跳变，但它和两次探地使用的姿势不同，且没有共享接触状态。相关代码在 `AppearancePresenter.cs` L225–234、L281–309、L343–347，`CharacterRig.cs` L157–179，`UprightStance.cs` L59–81。

**射线是实在的放大器，但不能据此认定图 1 一定踩在接缝上。** `PhysicsFootSurface` 用 `Physics.DefaultRaycastLayers` 向下取单次命中，忽略 Trigger。`GroundedFeet` 从脚底上 `0.25 m` 探到脚底下 `0.27 m`，命中失败或 `normal.y < .65` 立即退出。它不缓存 collider、命中高度或法线，也没有斜坡阈值滞回。呼吸或脚位微动跨过边缘、三角面或命中阈值时，能造成单脚目标突变。平整的单一平面上，这条路径不凭空制造随机跳变。两脚用相同的判断和参数，没有右腿专用分支。`GroundedFeet.cs` L11–22、L33–47、L49–99。

**Suomi 资产排除了右腿映射错误，支持“右腿更易触发”。**

- `Assets/Content/Data/Characters/Suomi.asset` L20、L25 指向 `Suomi.fbx` 和角色 `Locomotion.controller`。`Assets/Content/Data/Outfits/Suomi.asset` L20–29 没有另一个站姿控制器，也没有自定义脚底区域锚点。`CharacterRig.cs` L87–125 因而可走 bindpose 脚底锚点路径。
- `Assets/Content/Art/Characters/GFL2_Suomi/Suomi.fbx.meta` L163–210 的左右大腿、小腿、脚一一对应，未覆盖关节限位。L610–624、L645–709 显示两腿都挂在 Hips 下的镜像支链，左右小腿和脚的 rest 旋转几乎是单位四元数，段长均约 `0.40232 / 0.39080 m`，rest 两段夹角均约 `2.95°`。直接读 FBX 的蒙皮 Cluster 也确认两侧映射骨确实带蒙皮。未发现右踝轴特例。
- `Assets/Editor/AnimeShowcaseBake.cs` L125–131、L162–179 把 `AnimeIdle` 写入游戏步态树，`Assets/Content/Art/Characters/Locomotion.controller` L454–461 是零速分支，`AnimeShowcaseMotions.fbx.meta` L64–77 为 `0–180` 帧循环。直接读 FBX 原始曲线，右小腿 `Lcl Rotation.X` 为 **7.85°–13.90°**，左侧为 **18.03°–22.43°**，两侧首尾键值均一致。右腿在源动画里更直，没查到循环接缝跳键。这些是**源骨局部角度**，不是 Unity 重定向后每帧的膝角。没有实机轨迹，不能断言图 1 那一帧究竟是 pole 反号、射线跳变，还是两者叠加。
- 若同种扭动在大厅也出现，优先查 `UprightStance → TwoBonePose`。大厅每帧调用 `RelaxStance(1)`，不传地面采样，也没有对局的 `FitGround`。`Assets/Scripts/Presentation/Lobby/LobbyPreview.cs` L194–211。

### 核心代码与资产原文摘录

`Assets/StylizedCharacters/Runtime/TwoBonePose.cs` L15–43

```csharp
        /// <summary>Turns the root and middle joints toward a rig-local target and bend direction.</summary>
        public static bool Solve(Transform space, Transform root, Transform mid, Transform end,
            Vector3 localTarget, Vector3 localPole)
        {
            var origin = space.InverseTransformPoint(root.position);
            var upper = space.InverseTransformPoint(mid.position) - origin;
            var lower = space.InverseTransformPoint(end.position) - origin - upper;
            float upperLength = upper.magnitude, lowerLength = lower.magnitude;
            const float margin = .0001f;
            if (Mathf.Min(upperLength, lowerLength) <= margin) return false;

            var reach = localTarget - origin;
            var axis = reach.sqrMagnitude > margin * margin ? reach.normalized : (upper + lower).normalized;
            if (axis == Vector3.zero) axis = upper.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - lowerLength) + margin,
                upperLength + lowerLength - margin);
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
            var bend = Vector3.ProjectOnPlane(localPole, axis);
            if (bend.sqrMagnitude < margin * margin) bend = Vector3.ProjectOnPlane(upper, axis);
            if (bend.sqrMagnitude < margin * margin)
                bend = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right);
            var desiredUpper = along * axis + bend.normalized * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
            Rotate(space, root, Quaternion.FromToRotation(upper, desiredUpper));

            var midPoint = space.InverseTransformPoint(mid.position);
            var desiredLower = origin + axis * distance - midPoint;
            lower = space.InverseTransformPoint(end.position) - midPoint;
            Rotate(space, mid, Quaternion.FromToRotation(lower, desiredLower));
            return true;
```

`Assets/StylizedCharacters/Runtime/GroundedFeet.cs` L68–99

```csharp
            internal void Apply(IFootSurface surface, float floorHeight)
            {
                if (_solved || !_space || !_thigh || !_knee || !_ankle) return;
                var sole = _ankle.TransformPoint(_sole);
                float plant = 1f - Mathf.InverseLerp(.045f, .14f, sole.y - floorHeight);
                if (plant <= 0 || !surface.TryFind(sole + Vector3.up * ProbeUp, ProbeUp + ProbeDown, out var ground, out var normal) ||
                    normal.y < .65f) return;

                var anklePosition = _space.InverseTransformPoint(_ankle.position);
                var soleOffset = _space.InverseTransformPoint(sole) - anklePosition;
                var ankleRotation = TwoBonePose.Rotation(_space, _ankle);
                // Plane normals are covectors. Transpose removes the parent scale when comparing soles on slopes.
                var localNormal = _space.localToWorldMatrix.transpose.MultiplyVector(normal).normalized;
                var tilt = Quaternion.FromToRotation(ankleRotation * _soleUp, localNormal);
                tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, tilt, 40f), plant);
                var desiredSole = _space.InverseTransformPoint(Vector3.Lerp(sole, ground + normal * SoleClearance, plant));
                var pole = _space.InverseTransformVector(_knee.position - _thigh.position);
                _thighPose = _thigh.localRotation;
                _kneePose = _knee.localRotation;
                _anklePose = _ankle.localRotation;
                if (!TwoBonePose.Solve(_space, _thigh, _knee, _ankle, desiredSole - tilt * soleOffset, pole)) return;
                TwoBonePose.SetRotation(_space, _ankle, tilt * ankleRotation);
                _solved = true;
            }

            internal float DropBelow(IFootSurface surface, float floorHeight)
            {
                if (!_ankle) return 0;
                var sole = _ankle.TransformPoint(_sole);
                if (!surface.TryFind(sole + Vector3.up * ProbeUp, ProbeUp + ProbeDown, out var ground, out var normal) ||
                    normal.y < .65f) return 0;
                return Mathf.Max(0, floorHeight - ground.y);
```

`Assets/StylizedCharacters/Runtime/UprightStance.cs` L21–43

```csharp
        public void Apply(float weight, float worldGroundDrop = 0)
        {
            if (_applied || weight <= 0 || !_hips || !_left.Ready || !_right.Ready) return;
            float reserve = _basis.InverseTransformVector(Vector3.up * worldGroundDrop).magnitude;
            float lift = Mathf.Min(.063f * Mathf.Clamp01(weight), Mathf.Min(_left.Headroom(_basis), _right.Headroom(_basis)) - reserve);
            if (lift < .001f) return;
            _left.Remember(_basis);
            _right.Remember(_basis);
            _hipsBefore = _hips.localPosition;
            _hips.position += _basis.TransformVector(Vector3.up * lift);
            _left.Solve(_basis);
            _right.Solve(_basis);
            _applied = true;
        }

        public void Restore()
        {
            if (!_applied) return;
            _applied = false;
            _hips.localPosition = _hipsBefore;
            _left.Restore();
            _right.Restore();
        }
```

`Assets/Scripts/Presentation/Characters/AppearancePresenter.cs` L281–309

```csharp
        public void AlignWorldGun()
        {
            if (_third != null && _third.activeInHierarchy)
            {
                _rig.RestoreHitPose();
                float blinkTime = Mathf.Repeat(Time.time + _blinkOffset, 4.1f);
                float blink = blinkTime < .065f ? blinkTime / .065f : 1f - Mathf.InverseLerp(.095f, .235f, blinkTime);
                foreach (var (skin, index) in _eyelids)
                    skin.SetBlendShapeWeight(index, Mathf.SmoothStep(0, 100, blink));
                var basis=_third.transform;
                _rig.RelaxStance(_stanceWeight, PhysicsFootSurface.Shared, _footFloorHeight);
                _rig.Look(basis,_lookYaw,_lookPitch);
                // Move the planted sole to the floor while retaining the authored model scale.
                if (_stature)
                {
                    float origin = _stature.position.y;
                    float sole = (_rig.LowestSole(origin) - origin) * _feetWeight;
                    float floor = -_actor.GroundSkin * _feetWeight;
                    _stature.localPosition = Vector3.up * (floor - sole);
                }
                _rig.FitGround(PhysicsFootSurface.Shared, _footFloorHeight, _grounded);
                _rig.Flinch(_flinch,_hitZone);
                if (_worldGun)
                {
                    _worldInsert.Apply(_worldGun.transform,_worldAction.InsertOffset,_worldAction.Hinge);
                    if(_gun==Objective && _rig.Grip?.Valid==true)_rig.Grip.PoseDevice(basis,_worldGun.transform,_aim,false,_worldAction);
                    else if(_utility && _rig.Grip?.Valid==true)_rig.Grip.PoseKnife(basis,_worldGun.transform,null,_aim,false,0,_worldAction);
                    else if (_rig.Grip?.Valid==true)
                        _rig.Grip.Pose(basis,_worldGun.transform,_equipped,_aim,false,_swing,_worldAction,_worldInsert.Bounds,_eyeGrip);
```

`Assets/Content/Art/Characters/GFL2_Suomi/Suomi.fbx.meta` L690–709

```yaml
    - name: RightUpperLeg
      parentName: Bone_B18_18
      position: {x: 1.5126789e-14, y: 0.000000031227035, z: 0.0000000018698076}
      rotation: {x: -0.00000008940696, y: -1.3648479e-22, z: 6.6846987e-17, w: 1}
      scale: {x: 1, y: 1, z: 1.0000002}
    - name: RightLowerLeg
      parentName: RightUpperLeg
      position: {x: 8.618106e-15, y: -0.40214187, z: -0.012044752}
      rotation: {x: -0, y: -0, z: -1.220269e-29, w: 1}
      scale: {x: 1, y: 1, z: 1}
    - name: RightFoot
      parentName: RightLowerLeg
      position: {x: 2.2482016e-15, y: -0.38950688, z: -0.03177776}
      rotation: {x: 0.00000008940696, y: -8.149591e-22, z: -3.3087227e-22, w: 1}
      scale: {x: 1, y: 1, z: 1}
    - name: RightToes
      parentName: RightFoot
      position: {x: 5.551115e-16, y: -0.08768428, z: 0.09041338}
      rotation: {x: -0.00000005338506, y: 0.70710725, z: 0.7071064, w: -0.000000053385122}
      scale: {x: 1, y: 0.9999998, z: 0.9999998}
```

### 最小最干净的架构修复建议

先让**每条腿持有自己的稳定膝平面**。接近伸直时沿用上一帧可靠方向，以绑定姿势作为初始化和重置基准。恢复一定弯曲后再逐步跟随动画 pole。把这个策略放在腿部调用层，共用解析求解器不必改变手臂分支，也不需改 Suomi FBX。

接着让每脚每帧只产出一份接触结果，供抬髋和贴地共用。根据**最终踝目标**统一留伸展余量，对命中丢失和斜面切换做短滞回。首个实机验证只需同机同角色采左右脚的 `reach / 段长和`、pole 投影及分支、命中 collider 和法线，覆盖平地静止及一处斜坡接缝，即可判定图 1 的具体触发器。

## 【Issue 2】跑步时第一人称持枪手、武器及第三人称手部抖动

### 确切根因

**第一人称并没有切到相机空间持枪。** 对局 `_eyeGrip = _watch && view.ScopeLevel == 0`，但 `AlignWorldGun` 仍以 `view:false` 调 `WeaponGripRig.Pose`。`localEyes` 只加 `8.2 cm` 上移和 `6.7 cm` 右移。枪位仍取两侧 **UpperArm 根点**的中心，有枪托定义时改取右肩，并非取 `_camera.position`。枪位定好后，两手追枪上握点。世界分支还会调锁骨，并做三次臂长可达性修正，把枪和两个握点一起挪动。第一人称下可见的手也仍蒙在同一骨架上，`FirstPersonVisibility` 只拆网格、换图层和复制渲染器，不提供第二套动画或相机锚点。这条链同时解释了枪、持枪手为何一起动。`AppearancePresenter.cs` L176–204、L225–234、L276–309，`WeaponGripRig.cs` L41–103、L180–187、L221–250，`FirstPersonBody.cs` L12–43。

**第三人称是同一肩部平移传导链。** v20 的 `Look` 抵消约 85% 的骨盆**旋转**，在脊柱或胸骨上再分配瞄准角，未抵消 Hips 的**位移**。导入资源里，`AnimeRun` 与 `AnimeRunNeutral` 的 Hips 竖向源曲线峰谷差分别约 **13.8 cm / 14.5 cm**。这是 FBX 原始位移，不等于实机肩位振幅。游戏 `Upper Body` 层的权重为 1，以 `Hold` 覆盖上身。它没有使肩变成脱离骨盆位移的锚点。两种人称的握点都直接继承这部分步态，臂长修正再随肩位和瞄准角改变。`Assets/Content/Art/Characters/Locomotion.controller` L245–269、L277–289、L378–398，`Assets/Editor/LocalBodyBake.cs` L31–52，`CharacterRig.cs` L204–235、L246–258。

**排除了三个容易误判的原因。**

- **`_stature` 不是持续正常跑速下的上下振源。** 速度达到 `1.5 m/s`，`_feetWeight` 就为 0，`LowestSole` 项和 floor 项同时归零，`_stature.localPosition` 写入零偏移。起步、停步、很慢的移动仍可能传导脚底偏移。另有一个真实残留是 `_stanceWeight` 在站立跑时仍为 `.5`，`RelaxStance` 理论上可抬髋至 `31.5 mm`，实际还受 `Headroom` 和探地余量限制。`AppearancePresenter.cs` L225–234、L291–301。
- **`WeaponActionPose.Sample` 没有跑步正弦或噪声。** 唯一振荡是射击后 `.24 s` 窗口内衰减的 `cos(age*40)`。不射击、不换弹、不检视时，不存在这类跑步振源。近墙时另有独立的 `SphereCast` 压枪分支，不能解释开阔地匀速跑。`WeaponActionPose.cs` L56–95，`AppearancePresenter.cs` L245–254。
- **本地对局没有查到相机比手或枪晚一帧的更新错误。** `Update` 先消费 50 Hz 模拟 tick，再用同一个 `alpha` 计算相机眼位和身体脚位。Animator 评估后，`LateUpdate` 才做世界枪 IK。相机眼位来自 `ArenaPawn` 和蹲姿，不来自头骨。共有的电机平移已做同源插值，**相机相对枪的步频摆动主要来自额外的肩部运动**。超过三步追帧窗口时，帧时波动可以放大观感。联机则是预测位置直接供相机、远端成员独立做快照插值，`Present` 没传本地 `alpha`，不能套用离线结论。`LocalGame.cs` L59–68、L677–695、L761–791、L848–891，`ArenaPawn.cs` L24–31，`LocalGame.Online.cs` L145–185，`SeatRoster.cs` L173–179，`MatchRules.cs` L20。

### 核心代码与资产原文摘录

`Assets/Scripts/Presentation/Characters/WeaponGripRig.cs` L41–64

```csharp
        public void Pose(Transform body, Transform mount, WeaponDefinition weapon, Quaternion aim, bool view, float swing=0,
            WeaponActionPose action=default, Bounds? insert=null, bool localEyes=false)
        {
            if (!Valid || !mount || !weapon) return;
            if(weapon.Class==WeaponClass.Knife){PoseKnife(body,mount,weapon,aim,view,swing,action);return;}
            bool pistol = weapon.Class == WeaponClass.Pistol;
            var rotation = aim * (view ? Quaternion.Euler(pistol ? -3.5f : 2.6f, pistol ? -7f : -3.2f, 0) : Quaternion.identity) * Quaternion.Euler(action.Angles) * weapon.Rotation(view);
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
            var rightPalm = Quaternion.LookRotation(new Vector3(.29f,-.06f,.96f),Vector3.up);
            bool wrap = pistol || weapon.UprightSupport;
            var leftPalm = wrap ? Quaternion.LookRotation(new Vector3(.07f,.14f,.99f),Vector3.up)
                : Quaternion.LookRotation(new Vector3(.85f,.18f,.49f),Vector3.forward);
            var rightTarget = _right.WristTarget(mount.TransformPoint(weapon.Grip),rotation * rightPalm);
```

`Assets/StylizedCharacters/Runtime/FirstPersonVisibility.cs` L106–132

```csharp
        private static Renderer CopyRenderer(Part part, Mesh mesh, string name, ShadowCastingMode mode)
        {
            var pivot = new GameObject(name) { layer = part.Layer };
            pivot.transform.SetParent(part.Source.transform, false);
            Renderer renderer = null;
            if (part.Body)
            {
                var skin = pivot.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = part.Body.bones;
                skin.rootBone = part.Body.rootBone;
                skin.localBounds = part.Body.localBounds;
                skin.quality = part.Body.quality;
                renderer = skin;
            }
            else if (part.Source is MeshRenderer && part.Source.TryGetComponent<MeshFilter>(out var filter))
            {
                pivot.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                renderer = pivot.AddComponent<MeshRenderer>();
            }
            if (!renderer) { Destroy(pivot); return null; }
            renderer.sharedMaterials = part.Source.sharedMaterials;
            renderer.renderingLayerMask = part.Source.renderingLayerMask;
            renderer.lightProbeUsage = part.Source.lightProbeUsage;
            renderer.probeAnchor = part.Source.probeAnchor;
            renderer.receiveShadows = part.Source.receiveShadows;
            renderer.shadowCastingMode = mode;
```

`Assets/Scripts/Presentation/Characters/CharacterRig.cs` L204–235

```csharp
        public void RestoreHitPose()
        {
            if (_hitApplied && Chest) Chest.localRotation = _beforeHit;
            _hitApplied = false;
            if (_lookApplied) for (int i=0;i<_lookBones.Length;i++) if(_lookBones[i]) _lookBones[i].localRotation=_lookRest[i];
            _lookApplied=false;
        }

        public void Look(Transform basis,float yaw,float pitch)
        {
            if (_lookApplied || !Head) return;
            yaw=Mathf.Clamp(yaw,-58,58);pitch=Mathf.Clamp(pitch,-82,82);
            // Undo the animated pelvic rotation in the character frame before distributing the aim.
            // The authored hold supplies the upper-body pose while the hips keep their gait.
            var stabilize = Quaternion.identity;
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
            }
            _lookApplied=true;
        }
```

`Assets/Scripts/Presentation/Match/LocalGame.cs` L848–868

```csharp
        private void Draw()
        {
            var self = _ports[0].Read();
            var watched = self.Health > 0 ? self : _ports[0].WatchTeam();
            bool publicOnly = watched.Seat < 0;
            float alpha = Mathf.Clamp01((float)(_time * MatchRules.TickRate));
            bool mouseLook=watched.Seat==self.Seat && _drivers[self.Seat]==_keyboard && !MenuOpen && self.Match.Phase!=RoundPhase.Finished;
            bool orbit = Orbiting(watched);
            PositionCamera(watched,publicOnly ? default : _actors[watched.Seat].RenderEye(alpha),mouseLook,alpha);
            for (int i=0;i<_avatars.Length;i++)
            {
                _actors[i].InterpolateVisuals(alpha);
                _hudSeats[i]=_ports[i].Read();
                _avatars[i].Present(_hudSeats[i],watched.Seat==i && !orbit,alpha);
            }
            _world.SetLocalView(!publicOnly && watched.Seat==0 && _drivers[0]==_keyboard ? _actors[0].RenderEye(alpha) : (Vector3?)null);
            DrawWorld(_match,publicOnly,_match.Public.Tick+alpha);
            _hud.Present(self,watched,_hudSeats,movingTargets:_match.MovingTargets);
            UpdatePointer();
            _audio.Present(watched,_world);
        }
```

`Assets/Scripts/Presentation/Characters/WeaponActionPose.cs` L73–95

```csharp
            else
            {
                float inspectAge = (frame - seat.InspectTick) * SeatMovement.StepTime;
                if (actions?.inspect != null) Apply(ref pose, actions.inspect, inspectAge);
                else if (weapon) Inspect(ref pose, weapon.Inspect, inspectAge);
                float age=(frame-seat.LastShotTick)*SeatMovement.StepTime;
                if (weapon && weapon.Class == WeaponClass.Knife && seat.LastShotTick >= seat.EquipTick)
                    Apply(ref pose, actions?.Attack(seat.LastMelee), age);
                if(weapon && weapon.Class!=WeaponClass.Knife && seat.LastShotTick>=seat.EquipTick && age>=0 && age<.24f)
                {
                    float kick=Mathf.Exp(-age*28f)*Mathf.Cos(age*40f);
                    float side=(seat.LastShotTick%3-1)*.75f;
                    pose.Offset+=new Vector3(side*.004f,.006f,-.036f)*kick;
                    pose.Angles+=new Vector3(-3.3f,side,1.65f*side)*kick;
                }
            }
            float draw = DrawProgress(seat,alpha);
            pose.Dip = draw < SwapPoint ? Ease(0,SwapPoint,draw) : 1 - Ease(SwapPoint,1,draw);
            pose.Offset += new Vector3(.036f, view ? -.29f : -.13f, .025f) * pose.Dip;
            pose.Angles += new Vector3(22, 9, -13) * pose.Dip;
            if (!view) { pose.Angles *= .56f; pose.Offset *= .65f; }
            pose.Angles *= scale; pose.Offset *= scale; pose.InsertOffset *= scale; pose.Release *= scale; pose.Handle *= scale;
            return pose;
```

### 最小最干净的架构修复建议

**拆开“握持目标从哪来”和“怎么解手臂”。** 第一人称用当帧相机的 aim-space 锚点生成可见握点，保持后坐、换弹与近墙动作。不要让世界分支的三次臂长修正重新把相机空间枪拉回肩的步频上。若共享骨架下无法同时满足可达性和稳定性，再复用已有 `view:true` 的手臂路径，只分离本地可见表现，保留世界枪、影子和枪口反馈。

第三人称继续用同一套握点约束，但把起点改为相对角色呈现根的稳定胸肩锚点，只混入少量平滑的动画肩位偏差。先别改 50 Hz 或相机执行顺序。用一条不开枪的直跑记录 `camera.InverseTransformPoint(grip)`、肩中心、`_stature.localPosition.y` 及 reach correction，即可区分步频幅度、帧时抖动和手臂极限造成的尖峰。

## 【Issue 3】大厅及 DustII 阴影下的 Rover 脸、皮肤发黑

### 确切根因

**大厅没有专用的 DanbaidongRP 天光，不等于没有探针。** `LocalGame` 把 `_preview` 实例化为 `LobbyPreview`（L522）。大厅舞台有三盏点光，主、补、轮廓的强度分别为 `8 / 5 / 7`，范围 `9 / 9 / 10 m`。它不建 Volume。`MapLight(false)` 关闭 `_matchVolume`，优先级 10 的 `_globalGrade` 使用 `CompetitiveDay.asset`，它只有 Bloom、Tonemapping、ColorAdjustments，没有 `VisualSky` 或 `GradientSky`。`Competitive.asset` 提供的旧 `RenderSettings.skybox` 和三色环境不会填入角色使用的 `_AmbientProbeData`。`LocalGame.cs` L234–242、L339–368，`Assets/Content/UI/Competitive.asset` L20–34，`Assets/Scenes/Maps/CompetitiveDay.asset` L63–68、L79–84、L119–136。

实际回退是管线**默认 Gradient**，不是零值。`ProjectSettings/GraphicsSettings.asset` L49、L69–70 指向 Danbaidong PC 和全局设置，`Assets/Settings/Danbaidong_GlobalSettings.asset` L145–149 指向 `Assets/DefaultVolumeProfile.asset`。其中 `VisualSky` 为 `Gradient`，顶部 `(.747,0,1)`、中部 `(1,.667,.676)`、底部白、曝光默认 `0 EV`，相关覆盖位关闭，值与组件类默认一致。**这是未经大厅校准的粉紫天光，不是可以凭源码判定为“极暗”的天光。** 此外大厅仍在用 `LocalMatch.unity` 的 Daylight。按其旋转和管线的负 Z 取光规则计算，入射方向约为 `(+.364,+.743,−.561)`，而默认大厅角色朝近 `+Z`，属于背上方日光。三盏点光会进角色直接光，但受距离和 `N·L` 衰减，不能替代正向主光或把暗面普遍抬起来。`Assets/DefaultVolumeProfile.asset` L631–675、L1485–1490，`LocalMatch.unity` L133–151、L205–219，`LobbyPreview.cs` L119–126、L238–246，`UniversalRenderPipelineCore.cs` L1854–1872，`PBRToonFace.shader` L533–569。

**对局动态 `Add<VisualSky>` / `Add<GradientSky>` 的重算链路是通的。** 源码和序列化设置不支持“动态 Add 不生效，局内一直采黑或旧 SH”的判断。

1. `LocalGame.ApplyDaylight` 克隆 `RenderReviewVolume.asset` 到 `_matchVolume.profile`，在启用前追加带覆盖位的组件。对局开启该 Volume，优先级 `20`。它在 Layer 0，`LocalMatch` 相机的 Volume Mask 为 `1`，即包含 Layer 0。相机更新选项 `2` 继承管线，PC 与 Low 的管线选项均为 `0`，即 Every Frame。`LocalMatch.unity` L249–283、L468–480，`Assets/Settings/Danbaidong_PC.asset` 和 `Danbaidong_Low.asset` L103–104，`Runtime/Data/UniversalRenderPipelineAsset.cs` L317–336。
2. Core 17.5 每帧读当前 `volume.profileRef.components`，会读取运行时新增的组件。`SkySystem.UpdateCurrentSky` 从合成后的栈取 `VisualSky` 和 `GradientSky`。`OnChanged` 是默认更新模式，哈希包括曝光、颜色和渐变参数。即使仍是同一个栈实例，参数变化也会触发更新。`Library/PackageCache/com.unity.render-pipelines.core@b19a46951e65/Runtime/Volume/VolumeManager.cs` L650–665、L795–839，`Runtime/UniversalRenderPipeline.cs` L837–839、L1314–1317，`Runtime/Sky/SkySystem.cs` L123–153、L509–524、L549–598，`Runtime/Sky/GradientSky/GradientSky.cs` L27–51。
3. RenderGraph 虽传入 `false, false, false`，命中更新分支后会把 `updateAmbientProbe` 设回 `true`。它绘制六面天空 cubemap，卷积并打包成七个 `float4`，再由 `CharacterForwardLighting` 绑定给材质。黑 fallback 只在设置无效或 diffuse buffer 不存在、无效时使用。`ambientProbeIsReady` 是 CPU 读回标志，读回已注释，**不参与 GPU buffer 选择**。`Runtime/UniversalRendererRenderGraph.cs` L945–958、L1716–1720，`Runtime/Sky/SkySystem.cs` L280–287、L316–339、L392–449、L611–626，`Shaders/Sky/AmbientProbeConvolution.compute` L206–232。以上管线路径均在 `Packages/com.unity.render-pipelines.danbaidong/` 下。

**Rover 脸和脖子的暗部是两条材质路径，不能一起归咎于地图阴影。** 按材质 GUID 反查，脸使用 `PBRToonFace.shader`，皮肤使用 `PBRToonBase.shader`，不是名为 `PBRToonBody.shader` 的文件。

- **脸**的 `_SceneShadowWeight = 0`，令 `shadowScene` 恒为 1。DustII 屏幕空间阴影值虽被读取，却不能从该分支把脸部直射压黑。实际面部明暗取决于 `_FaceLightMap` 的 **R 距离场、A 区域遮罩**、刘海遮罩和 `.46` 的形体权重。没有独立的 `_FaceShadow` 材质开关。更关键的是，Face 将 `_Occlusion = .20` **直接当作间接光保留率**，整个间接漫反射和间接高光都只留两成。`PBRToonFace.shader` L350–362、L398–407、L464–475、L503–505，`PBRToon.hlsl` L136–142、L169–176。
- **皮肤**的 Base Shader 读取场景阴影，光栅路径还可与逐物体阴影取最小值。它把阴影压到漫反射 Ramp 较暗区，并压低直射高光。它的 `.75` AO 参数与脸的语义不同，保留率是 `lerp(1−.75, 1, PBRMask.b)`。Rover 皮肤原图蓝通道中位数 `233/255`，对应保留率约 `.935`，不是全皮肤被 AO 压到 `.25`。`PBRToonBase.shader` L471–477、L543–588。
- **四个材质都启用 `_SHADOW_RAMP`**，实际直射影色取纹理，不是材质里序列化的 `_ShadowColor`。`_ReceiveShadows: 1` 在部分 `.mat` 中有值，但这两个 `CharacterForward` 阴影分支不读它，也不以 `_RECEIVE_SHADOWS_OFF` 分支控制。不要用这个字段替代 Face 的 `_SceneShadowWeight`，或推断 Base 的屏幕阴影会关闭。`PBRToonFace.shader` L134–157、L435–475、L644–647，`PBRToonBase.shader` L276–298、L543–568、L812–815。

| 材质及精确位置 | 生效的关键值 | SH 漫反射系数 |
|---|---|---|
| `Assets/Content/Art/Characters/Aegis_Rover/Rover_T02.mat` L14–18、L271–274、L370–373、L438–441、L509、L586–612、L765–772 | Face，场景阴影权重 `0`，影强 `.74`，AO `.20`，间接漫反射 `.38`，间接高光 `.025` | `.85 × .20 × .38 = .0646` |
| `Assets/Content/Art/Characters/Aegis_Rover/Rover_Skin.mat` L14–16、L73–84、L119–146、L157–163、L183–185 | Base，影强 `.74`，AO 量 `.75`，间接漫反射 `.38`，间接高光 `.055` | 按原图 B 中位数约 `.3021` |
| `Assets/Content/Art/Characters/GFL2_Suomi/Suomi_Face.mat` L14–18、L84–87、L123–125、L149–158、L169–176、L201–203 | Face，场景阴影权重 `0`，影强 `.57`，AO `.20`，间接漫反射 `.52`，间接高光 `.025` | `.0884` |
| `Assets/Content/Art/Characters/GFL2_Suomi/Suomi_Skin.mat` L14–16、L73–84、L119–146、L157–163、L183–185 | Base，影强 `.57`，AO 量 `.75`，间接漫反射 `.52`，间接高光 `.055` | 原图 B 中位数 `255/255`，约 `.4420` |

四者 `_EnvColorLerp=.15`，即在间接环境混合中 **85% 权重给 SH、15% 给 `_SelfEnvColor (.16,.18,.25)`**。表中系数尚未乘 `diffuseFGD` 和底色，不是最终像素的占比。同样的入射环境下，Rover 脸的 SH 项系数只有 Suomi 脸的 **73%**。另外，读取 `Assets/Content/Art/Characters/LookDevelopment/` 下 `FaceRamp.png`、`SkinRamp.png`、`SuomiFaceRamp.png`、`SuomiSkinRamp.png`，在各材质 `shadowArea` 原始值接近 0 时对应的 `U=.26 / .43`、`V=.125` 处，Rover 和 Suomi 的原图近邻 RGB8 分别为 **`237,206,206` / `245,227,231`**。这是 sRGB 纹理值，未含 GPU 采样、灯强或色调映射。它证实 Rover 的影色响应比 Suomi 更深、更暖，并非 `_ShadowColor` 字段造成的差异。

**RenderReview 的优势不等于“开了一盏很强的补光”，也不是 `RenderSettings.skybox`。** 查看室明确把 `RenderSettings.skybox = null`，用专用 Volume 和相机层掩码。Studio 与对局天空都为 `−.52 EV`，但 Studio 底色 `(.67,.63,.58)` 高于对局的 `(.62,.60,.57)`，顶中颜色也略有差别。Studio 主光从前侧入射，`1.52`、白色 `(1,.985,.965)`、`2.2°`。`_fill` 是 `1.22` 的点光，其 **直接漫反射及高光乘 `.09`**，还要乘距离、方向和阴影项。它的 rim 乘 `.12`，outline 为零。`_rim.baseContribution = 0`，不加脸或皮肤的底光。`RenderSettings.skybox` 和 `ambientLight` 对这里的 **SH 输入没有直接贡献**，但仍可影响别的渲染路径。对局与查看室默认共享 `RenderReviewVolume.asset` 的 `postExposure=0`，不能把差别归给默认后期曝光。`RenderReviewStage.cs` L73–85、L112–157、L327–348、L388–390，`Assets/Settings/RenderReviewVolume.asset` L137–153，`PBRToonFace.shader` L538–569，`PBRToonBase.shader` L621–652。

**结论边界**：能准确给出 Face 场景阴影权重、遮蔽系数、Ramp 分支和查看室灯光乘数，但当前没有图 2 像素对应的 GPU 帧。无法把具体像素分解成“天光占 X%、补光占 Y%”。尤其不能把脸的暗灰当作 DustII 墙影直接乘黑的证据。对脖子和身体皮肤，场景阴影则确实进入了求值。

### 核心代码与资产原文摘录

`Assets/Scripts/Presentation/Lobby/LobbyPreview.cs` L47–65

```csharp
        public LobbyPreview(Transform owner, Camera camera, MatchPresentation style, ContentCatalog catalog)
        {
            _camera = camera; _style = style; _catalog = catalog;
            _matchFov = camera.fieldOfView; _matchFar = camera.farClipPlane;
            _stage = AppearancePresenter.NewRoot("队伍大厅",owner);
            _stage.transform.position = new Vector3(2000, 0, 0);
            if (style.lobbyBackdrop)
            {
                _backdrop = CreatePlane("晴空中庭背景", _stage.transform, style.lobbyBackdrop);
                _backdropRenderer = _backdrop.GetComponent<Renderer>();
                _backdropProperties = new MaterialPropertyBlock();
            }
            else if (style.lobbySet) AppearancePresenter.AddVisual(style.lobbySet,_stage.transform,Vector3.zero);
            _members = new GameObject("Party").transform;
            _members.SetParent(_stage.transform, false);
            Light("人物主光", new Vector3(-2.0f,3.0f,2.3f), new Color(1,.90f,.78f), 8,9);
            Light("人物补光", new Vector3(2.4f,2.0f,2.6f), new Color(.73f,.86f,1), 5,9);
            Light("背景轮廓光",new Vector3(.4f,2.6f,-2.3f),new Color(.55f,.83f,.91f),7,10);
        }
```

`Assets/Scripts/Presentation/Match/LocalGame.cs` L314–337

```csharp
            if (_presentation.renderReviewGrade)
            {
                var volumeRoot = new GameObject("Match character grading") { layer = gameObject.layer };
                volumeRoot.transform.SetParent(transform, false);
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
                gradientSky.exposure.Override(-.52f);
                gradientSky.top.Override(new Color(.58f, .74f, .89f));
                gradientSky.middle.Override(new Color(.86f, .84f, .80f));
                gradientSky.bottom.Override(new Color(.62f, .60f, .57f));
                MatchPresentation.ConfigureRayBias(_matchProfile);
                _camera.depthTextureMode |= DepthTextureMode.Depth | DepthTextureMode.MotionVectors;
                RenderPipelineManager.endCameraRendering += OnMatchCameraRendered;
```

`Packages/com.unity.render-pipelines.danbaidong/Runtime/Sky/SkySystem.cs` L549–587

```csharp
                var timeSinceLastUpdate = Time.realtimeSinceStartup - m_LastUpdateTime;

                // When update is not requested and the context is already valid (ie: already computed at least once),
                // we need to early out in two cases:
                // - updateMode is "OnDemand" in which case we never update unless explicitly requested
                // - updateMode is "Realtime" in which case we only update if the time threshold for realtime update is passed.
                // TODO: Check ambient and cubemap texture valid, exist: we need set it for shader, not exist: render.
                if (!updateRequired)
                {
                    if (skySettings.updateMode.value == EnvironmentUpdateMode.OnDemand)
                        return;
                    else if (skySettings.updateMode.value == EnvironmentUpdateMode.Realtime && timeSinceLastUpdate < skySettings.updatePeriod.value)
                        return;
                }

                int skyHash = ComputeSkyHash(sunLight, ambientMode, staticSky);
                bool forceUpdate = updateRequired;

                // TODO: need AcquireSkyRenderingContext, if the context was invalid or the hash has changed, this will request for an update.?
                //forceUpdate |= AcquireSkyRenderingContext;

                forceUpdate |= skyRenderer.DoUpdate(Time.frameCount);

                forceUpdate |= skySettings.updateMode.value == EnvironmentUpdateMode.OnChanged && skyHash != m_SkyParametersHash;
                forceUpdate |= skySettings.updateMode.value == EnvironmentUpdateMode.Realtime && timeSinceLastUpdate > skySettings.updatePeriod.value;


                if (forceUpdate)
                {
                    // Render sky to cubemap for indirect diffuse(SH, SphericalHarmonics) and specular(convolution cubemap)
                    TextureHandle skyCubemap = GenerateSkyCubemap(renderGraph, frameData);

                    // Compute ambient for shader SH use.
                    updateAmbientProbe = true;
                    if (updateAmbientProbe)
                    {
                        UpdateAmbientProbe(renderGraph, skyCubemap, OnComputeAmbientProbeDone);
                    }

```

`Packages/com.unity.render-pipelines.danbaidong/Runtime/Lighting/CharacterForwardLighting.cs` L101–129

```csharp
            cmd.SetGlobalTexture(ShaderConstants._ScreenSpaceShadowmapTexture, data.SSShadowsTexture);

            cmd.SetGlobalBuffer("_AmbientProbeData", data.ambientProbe);
            cmd.SetGlobalTexture("_SkyTexture", data.reflectProbe);


            cmd.DrawRendererList(data.rendererListBase);
            cmd.DrawRendererList(data.rendererListTrans);
            cmd.DrawRendererList(data.rendererListOutline);
        }

        internal void Render(RenderGraph renderGraph, ContextContainer frameData, TextureHandle colorTarget, TextureHandle depthTarget, uint batchLayerMask = uint.MaxValue)
        {
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Character Forward Lighting", out var passData, base.profilingSampler))
            {
                // Access resources
                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                passData.cameraData = cameraData;
                passData.batchLayerMask = batchLayerMask;

                passData.SSShadowsTexture = resourceData.screenSpaceShadowsTexture;

                // Sky Environment
                passData.ambientProbe = resourceData.skyAmbientProbe;
                passData.reflectProbe = resourceData.skyReflectionProbe;
```

`Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToonFace.shader` L462–481

```hlsl
                        }
                        
                        float shadowNdotL = SigmoidSharp(halfLambert, _ShadowOffset, _ShadowSmoothNdotL * 5);
                        float faceMapShadow = SigmoidSharp(faceSDF, i.faceLightDot.y, _ShadowSmoothNdotL * 5) * faceShadowArea;
                        float shadowScene = lerp(1, SigmoidSharp(shadowAttenuation, 0.5, _ShadowSmoothScene * 5), _SceneShadowWeight);
                        float shadowArea = min(faceMapShadow, shadowScene); // Face Modify shadow
                        shadowArea = min(shadowArea, hairShadowArea);
                        shadowArea *= lerp(1, smoothstep(.24, .88, halfLambert), _FaceFormWeight);
                        shadowArea = lerp(1, shadowArea, _ShadowStrength);

                        float3 shadowRamp = lerp(_ShadowColor.rgb, float3(1, 1, 1), shadowArea);
                        #ifdef _SHADOW_RAMP
                        shadowRamp = SampleDirectShadowRamp(TEXTURE2D_ARGS(_ShadowRampTex, sampler_ShadowRampTex), shadowArea).xyz;
                        #endif

                        // BRDF
                        float3 F = F_Schlick(fresnel0, LdotH);
                        float DV = DV_SmithJointGGX(NdotH, abs(NdotL), clampedNdotV, clampedRoughness);
                        float3 specTerm = F * DV;
                        float diffTerm = Lambert();
```

`Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToonBase.shader` L543–567

```hlsl
                        float shadowAttenuation = 1;
                        if (lightIndex == 0)
                        {
                            // Apply Shadows
                            // TODO: add different direct light shadowmap
                            #ifdef _RAYTRACING_SHADOWS
                                shadowAttenuation = SAMPLE_TEXTURE2D(_ScreenSpaceShadowmapTexture, sampler_PointClamp, screenUV).x;
                            #else
                                shadowAttenuation = SAMPLE_TEXTURE2D(_ScreenSpaceShadowmapTexture, sampler_PointClamp, screenUV).x;
                                #ifdef _PEROBJECT_SCREEN_SPACE_SHADOW
                                shadowAttenuation = min(shadowAttenuation, SamplePerObjectScreenSpaceShadowmap(screenUV));
                                #endif
                            #endif /* _RAYTRACING_SHADOWS */

                        }
                        
                        float shadowNdotL = SigmoidSharp(halfLambert, _ShadowOffset, _ShadowSmoothNdotL * 5);
                        float shadowScene = SigmoidSharp(shadowAttenuation, 0.5, _ShadowSmoothScene * 5);
                        float shadowArea = min(shadowNdotL, shadowScene);
                        shadowArea = lerp(1, shadowArea, _ShadowStrength);

                        float3 shadowRamp = lerp(_ShadowColor.rgb, float3(1, 1, 1), shadowArea);
                        #ifdef _SHADOW_RAMP
                        shadowRamp = SampleDirectShadowRamp(TEXTURE2D_ARGS(_ShadowRampTex, sampler_ShadowRampTex), shadowArea).xyz;
                        #endif
```

`Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToon.hlsl` L124–142

```hlsl
struct DirectLighting
{
    float3 diffuse;
    float3 specular;
};

struct IndirectLighting
{
    float3 diffuse;
    float3 specular;
};

void EvaluateIndirectDiffuse(inout IndirectLighting lighting, float3 diffuseColor, float3 normalWS, float upDirScale, float4 selfEnvColor, float envColorLerp, float diffuseFGD)
{
    float3 SHNormal = lerp(normalWS, float3(0,1,0), upDirScale);
    float3 SHColor = SampleSH9(_AmbientProbeData, SHNormal);
    SHColor = lerp(SHColor, selfEnvColor.rgb, envColorLerp);  
    lighting.diffuse += diffuseFGD * SHColor * diffuseColor;
}
```

`Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs` L112–140

```csharp
            _key = Lamp("Key", LightType.Directional, Vector3.zero);
            _key.shadows = LightShadows.Soft;
            var keyData = _key.GetUniversalAdditionalLightData();
            keyData.customShadowLayers = true;
            keyData.shadowRenderingLayers = 1u << 1; // MainLightShadows
            keyData.renderingLayers = 1u;
            keyData.angularDiameter = 2.2f;
            _fill = Lamp("Fill", LightType.Point, new Vector3(-2.4f, 1.35f, 0.9f));
            var fillData = _fill.GetUniversalAdditionalLightData();
            fillData.shapeRadius = 0.85f;
            fillData.baseContribution = 0.09f;
            fillData.rimContribution = 0.12f;
            fillData.outlineContribution = 0f;
            _rim = Lamp("Rim", LightType.Point, new Vector3(-1.6f, 2.25f, -1.9f));
            var rimData = _rim.GetUniversalAdditionalLightData();
            rimData.shapeRadius = 0.35f;
            rimData.baseContribution = 0.0f;
            rimData.rimContribution = 1.0f;
            rimData.outlineContribution = 0.25f;
            RenderSettings.sun = _key;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            var volume = Add("Studio environment").AddComponent<Volume>();
            volume.isGlobal = true;
            _environment = ScriptableObject.CreateInstance<VolumeProfile>();
            _environment.Add<VisualSky>(true).skyType.value = SkyType.Gradient;
            _sky = _environment.Add<GradientSky>(true);
            volume.sharedProfile = _environment;
```

### 最小最干净的架构修复建议

1. **大厅显式拥有自己的角色环境。** 让大厅状态启用一份含 `VisualSky + GradientSky` 的中性舞台 Profile，离开时停用。以查看室 Studio 为比对基准，同时校准大厅现有主光方向。把环境光与对局阴影/后期 Profile 分开管理，不依赖管线粉紫默认值，也不用加灯数量或拉后期曝光。
2. **局内先校准材质输入，不重写天光管线。** 保留地图受影，也保留 Face 屏蔽场景斑驳阴影的设计。先在 Rover 脸的材质预设上按 Face 的“间接光保留率”语义校准 `_Occlusion`，再用同一画面决定是否单独调整皮肤的间接漫反射或有效 Ramp。不要改此变体不读的 `_ShadowColor` 来碰运气，也不要把 `receiveShadows` 当总开关。v20 已把对局太阳运行值写为 `(1,.972,.940)`、`2.2°`，不应继续用 `SandstoneDaylight.asset` 的烘焙色推断运行时脸发黑。`LocalGame.cs` L253–274。
3. **一次三场景对照即可验真。** 固定 Rover、朝向、相机角度与后期，抓大厅、查看室 Studio、DustII 阴影各一帧。核对相机栈中的 Gradient 参数、`UpdateAmbientProbe` 的 cubemap 与 buffer、`Character Forward Lighting` 绑定，以及脸和脖子各一处像素的直接光和间接光。这样才能给出实机贡献占比，或发现源码配置之外的 GPU 异常。