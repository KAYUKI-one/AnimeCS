# v22 只读终审｜现状简报 + 核心代码原文摘录

**Rover 的局内灰脸已定位到材质槽错绑。** 衣装分区把脸从第 2 槽移到第 4 槽，但脸部光照仍写旧槽。DustII 的雾也确实在进局时被重新打开。第一人称应先校准世界 FOV 和持枪构图，再处理确实存在的镜头位移与联机步进。**现有测量不支持缩放整张地图。**

## 【问题 1】Rover 灰脸、亮脖子与 DustII 灰雾

### 确切根因

**局内有 `CharacterFaceLighting`，但它绑的是换装前的材质槽。** `RenderReviewStage.cs:273–281` 和 `AppearancePresenter.cs:183–203` 都通过 `CharacterRig` 创建 `HeadMount` 并绑定脸光。区别是局内随后调用 `WearablePresenter.Apply`，同一个 Renderer 的 `sharedMesh` 和 `sharedMaterials` 被成套替换，脸光缓存没有重建。查看室没有这次替换。

| Rover 材质 | 原 FBX 槽，从 0 起算 | 局内 `RoverBody0` 槽 | 实际结果 |
|---|---:|---:|---|
| `Rover_T01` 眼睛 | 1 | 3 | 碰巧收到原睫毛槽的方向更新 |
| `Rover_T02` 脸 | **2** | **4** | **收不到方向更新**。每帧仍写槽 2，那里现在是衣料 |
| `Rover_Lash` 睫毛 | 3 | 5 | 收不到方向更新 |
| `Rover_Skin` 裸肤 | 5 | 9、10 | 本来就不走脸部 SDF |

槽位由 FBX 原始三角索引、`Assets/Editor/WearableBake.cs:115–139` 的分区顺序、`Assets/Content/Data/Outfits/Rover.asset:37–50` 的材质 GUID 和 `Assets/Content/Art/Wearables/RoverBody0.asset` 交叉核对。`Rover_T02` 的 **6,957 个索引**完整落在新槽 4。按第一人称可见位图逐三角复算，槽 4 **保留 0 个三角形**。`FirstPersonVisibility` 的确不复制材质属性块，但它只处理被观察席的裁切副本，不能解释两个世界模型同时灰脸。错绑发生在它之前。依据为 `Assets/StylizedCharacters/Runtime/FirstPersonVisibility.cs:43–64,106–145`。

`CharacterFaceLighting` 在执行顺序 `1200` 的 `LateUpdate` 用 `HeadMount.forward/right/position/worldToLocalMatrix` 写入逐槽属性块。`_HeadCenterWS` 是头挂点位置，不是另算的 `FaceCenter`。Rover 实际使用的 `PBRToonFace` 顶点 SDF 读前、右轴，`_WorldToHeadMatrix` 是 `AllDirSDF` 变体的输入，`_HeadCenterWS` 则参与刘海和睫毛的视角偏移。**真正的问题是最终脸槽没收到值，不是更新太早或头骨少转了 90°。** 依据为 `Assets/Scripts/Presentation/Characters/CharacterRig.cs:129–149,212–234`。

### 量化数据与核心代码摘录

DustII 太阳旋转是俯仰 `50°`、方位 `317°`，从角色指向光源的水平向量是 `137°`。脸槽 4 回退到材质默认的 `+Z/+X` 后，`faceLightDot.y = saturate(.42 − .5 × cos 137°) = .7857`，两张脸转身时这个门槛都不跟着转。用实际 FBX 的 UV1 和 `RoverFaceSDF.png` 离线采样，**中央正脸有 0% 的面积样本越过 SDF 半亮门槛，平均门控值仅 `.038`**。这不是最终屏幕亮度，但直接解释了为什么朝向不同，仍看不到预期的受光半脸。查看室槽位没变，SDF 会正常转。以正向初始姿态举例，查看室 `Rim` 预设是 `108°` 侧逆光，阈值约 `.5745`，不是 DustII 错绑后的 `.7857`，且还有侧填光。依据为 `Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs:112–133,327–348` 和 `Assets/Scenes/Maps/DustII/DustII.unity:3548–3565,3627`。

| 当前工作区参数 | 脸 `Rover_T02.mat` | 颈 `Rover_Skin.mat` |
|---|---|---|
| 底色与贴图 | `.970/.975/.970` × `Rover_T02.png`，正脸采样约 RGB8 `243/206/200` | 近白 × `Rover_T03.png`，颈前采样约 `254/217/208` |
| Ramp、偏移、强度 | `FaceRamp`，`.42`，`.59` | `SkinRamp`，`.41`，`.59` |
| 间接漫反射、遮蔽 | `_IndirDiffIntensity=.50`，固定保留 `.58` | 同为 `.50`，但 Base 按 PBR 遮罩算。颈部实测 B≈`.980`，保留约 `.985` |
| 主光颜色 | `_MainLightColorLerp=.24` | `.18`。两者 `_SelfLight` 都是 `1.40/1.38/1.36`，没有用于该链路的 `_DirectLightColor` |

贴图值是按 FBX 正面投影加权的原图采样，不是截图像素。两张 Ramp 在实测的 `U=.41` 和 `.705` 上分别同为 `240/210/209` 和 `252/224/219`，不是 Ramp 贴错。乘入相同的 SH 混合权重 `.85` 后，脸／颈的 SH 漫反射系数约为 **`.247 / .419`**，尚未乘底色和 BRDF。v21 的间接光调亮已生效，但没有修复槽位。材质依据为 `Assets/Content/Art/Characters/Aegis_Rover/Rover_T02.mat:63–66,119–122,271–274,370–393,438–439,474,509,586–612,700,723–724,765–766` 和同目录 `Rover_Skin.mat:29–32,73–84,139–163,174,183–185`。

**刘海和地图阴影不是这次全脸发灰的首因。** 实际刘海 Pass 是 `CharacterFringe.shader` 的 `UniversalGBuffer/GBufferBase`，受深度和模板测试约束，给 `_GBuffer0.r` 写标记，并不是独立的 `CharacterHairShadow` 深度贴图。脸部主 Pass 读标记后，`.5` 的权重把 `hairShadowArea` 封顶为 `.5`。脸的 `_SceneShadowWeight=0` 则让 `shadowScene` 恒为 `1`。随后 `R × A` 的 SDF 门控与刘海取最小值，乘上 `.46` 权重的 `halfLambert` 形体项，再经 `.59` 影强调到 Ramp。代码里虽算了 `shadowNdotL`，脸的 Ramp **不使用它**，颈部的 Base Shader 则用它。仅凭静态代码不能断言截图的刘海标记覆盖率，但无需假设刘海罩满全脸即可解释症状。依据为 `Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/Helpers/CharacterFringe.shader:36–58,142–175` 及该包 `Shaders/Material/PBRToon/PBRToonFace.shader:317–354,398–407,438–475,503–505,577–604`、`PBRToonBase.shader:465–487,543–566`。

**DustII 的雾是实打实开的，但近景灰白不能全算在雾上。** `LocalGame.cs:347–351` 关的是初始化时的雾。进局时 `MapLight(true)` 激活 DustII additive scene，再应用 `SandstoneDaylight`。场景和预设都是 Exp²、密度 `.004`、暖灰色 `(.89,.85,.82)`。按 Exp² 估算，视深 `10 / 50 / 100 / 150 m` 的雾混入约 `0.16% / 3.9% / 14.8% / 30.2%`。`LayeredSurface` 确实调用 `MixFog`，这能解释远街和天际发灰，解释不了几米内的脸颈断层。另一路 `AtmosphericFog` 没发现启用覆盖。依据为 `Assets/Scripts/Presentation/Match/LocalGame.cs:236–276,399–418,443–464,617–625`、`Assets/Scenes/Maps/DustII/DustII.unity:14–40`、`Assets/SoftEnvironment/SandstoneDaylight.asset:15–25`、`Assets/SoftEnvironment/LayeredSurface.shader:106,130,171` 和 `Assets/DefaultVolumeProfile.asset:1274–1282`。

近景有两处明确的压对比输入。其一，地图的 `SunlitStreet` 本来是 **ACES、曝光 `+.3`、对比 `+2`、饱和 `+2`、Bloom `1.35/.065/.42`**，但对局优先级 `20` 的全局查看室 Profile 覆盖了优先级 `10` 的地图 Grade，实际变成 **Gran Turismo、曝光 `0`、对比 `0`、饱和 `+6`、Bloom 阈值／强度／散射 `.75/.52/.58`**。这不是负饱和，而是更容易在亮面附近泛白的 Bloom。其二，所查卷帘门和拱墙的 `Painted Masonry` 有偏冷的间接光下限 `(.39,.45,.54)`，软化日光的 `_BandStrength=.67`。局内 `GradientSky` 曝光已经是 `−.52 EV`，与 Studio 相同，但颜色不同，角色实际采的是管线生成的 SH，不能拿 `RenderSettings.ambient*` 当作脸部实测。局内还把预设太阳色从 `(1,.921,.803)` 改为更接近白色的 `(1,.972,.940)`。这些是与 CS2 暖阳反差不同的可查输入，尚未做同机位像素对照。依据为 `Assets/Settings/RenderReviewVolume.asset:13–24,137–200`、`Assets/Scenes/Maps/DustII/SunlitStreet.asset:13–27,79–84,119–136`、`Assets/Scripts/Presentation/Match/LocalGame.cs:238,272–275,316–344`、`Assets/SoftEnvironment/SoftLighting.hlsl:26–55`。 [Valve 的 CS2 渲染介绍](https://www.counter-strike.net/cs2)

<details>
<summary>核心源码原文｜脸槽绑定、替换和读取</summary>

`Assets/Scripts/Presentation/Characters/AppearancePresenter.cs` 第 183–204 行

```csharp
                _third = NewRoot("Third person", _actor.Visuals);
                var character = outfit != null && outfit.Character != null ? outfit.Character : _catalog.Character;
                _stature=new GameObject("角色身形").transform; _stature.SetParent(_third.transform,false);
                _stature.localScale = Vector3.one;
                var body=AddVisual(character.Model,_stature,Vector3.zero);
                var animator = body ? body.GetComponentInChildren<Animator>(true) : null;
                bool humanoid = animator && animator.avatar && animator.avatar.isValid && animator.isHuman;
                _leftForefoot = humanoid ? animator.GetBoneTransform(HumanBodyBones.LeftToes) ?? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
                _rightForefoot = humanoid ? animator.GetBoneTransform(HumanBodyBones.RightToes) ?? animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
                _crouchSlopeDrop = 0f;
                _rig=new CharacterRig(body,character,outfit ? outfit.PoseController : null,
                    alwaysAnimate:watch, regions:outfit ? outfit.Regions(false) : null,
                    secondaryMotionProfile:_style ? _style.secondaryMotion : null);
                var localWearables=new System.Collections.Generic.List<Renderer>();
                WearablePresenter.Apply(_catalog,_worn,outfit,false,body,_rig,localWearables);
                if (outfit != null) _rig.BindClothing(AddVisual(outfit.Model, _stature, Vector3.zero));
                var mark = AddVisual(character.Insignia(_side), _stature, Vector3.zero);
                bool followsSkin = mark && mark.GetComponentInChildren<SkinnedMeshRenderer>(true) && _rig.BindClothing(mark);
                _mark = mark && !followsSkin ? mark.transform : null;
                BindSurfaces(view.Seat);
                _localBody=new FirstPersonBody(_third,outfit,localWearables);
                if (_rig.SecondaryMotion) _rig.SecondaryMotion.SetViewCamera(_camera);
```

`Assets/Scripts/Presentation/Characters/CharacterFaceLighting.cs` 第 37–67 行

```csharp
            List<(Renderer, int)> faces = null;
            foreach (var renderer in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                    if (materials[slot] && (materials[slot].HasProperty(FaceMap) || materials[slot].HasProperty(HeadCenter)))
                        (faces ??= new()).Add((renderer, slot));
            }
            if (faces == null) return;
            if (!body.TryGetComponent<CharacterFaceLighting>(out var lighting))
                lighting = body.AddComponent<CharacterFaceLighting>();
            lighting._properties ??= new MaterialPropertyBlock();
            lighting._basis = basis;
            lighting._faces = faces;
            lighting.LateUpdate();
        }

        private void LateUpdate()
        {
            if (!_basis) return;
            foreach (var (renderer, slot) in _faces)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(_properties, slot);
                _properties.SetVector(Front, _basis.forward);
                _properties.SetVector(Right, _basis.right);
                _properties.SetVector(HeadCenter, _basis.position);
                _properties.SetMatrix(HeadMatrix, _basis.worldToLocalMatrix);
                renderer.SetPropertyBlock(_properties, slot);
            }
        }
```

`Assets/Scripts/Presentation/Characters/WearablePresenter.cs` 第 30–47 行

```csharp
            var regions=outfit.Regions(view);
            if(regions==null)return;
            foreach(var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach(var region in regions)
            {
                if(region.source!=skin.sharedMesh || !region.partitioned)continue;
                var mats=(Material[])region.materials.Clone();
                for(int i=0;i<mats.Length;i++)
                {
                    int slot=region.slots[i];
                    if(slot<0 || !choices[slot])continue;
                    var choice=choices[slot];
                    if(choice.Model(view,outfit.Character) && outfit.HiddenRegion)mats[i]=outfit.HiddenRegion;
                    else if(choice.Material)mats[i]=choice.Material;
                }
                skin.sharedMesh=region.partitioned;skin.sharedMaterials=mats;break;
            }
        }
```

`Packages/com.unity.render-pipelines.danbaidong/Shaders/Material/PBRToon/PBRToonFace.shader` 第 464–481 行

```hlsl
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

`Assets/SoftEnvironment/DaylightPalette.cs` 第 31–49 行

```csharp
        public void ApplyToActiveScene(Light sun)
        {
            if (!sun || sun.type != LightType.Directional || sun.gameObject.scene != SceneManager.GetActiveScene())
                throw new System.ArgumentException("Select a directional light in the active scene.", nameof(sun));
            RenderSettings.sun = sun;
            sun.color = _sunlight;
            sun.intensity = _intensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = _shadowStrength;
            if (_skybox) RenderSettings.skybox = _skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = _skyLight;
            RenderSettings.ambientEquatorColor = _horizonLight;
            RenderSettings.ambientGroundColor = _groundLight;
            RenderSettings.fogColor = _haze;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = _hazeDensity;
            RenderSettings.fog = _hazeDensity > 0;
        }
```

</details>

### 最小最干净的修复建议

1. **先修最终槽位绑定。** 保留 `HeadMount` 和刘海代理的一次性创建，在 `WearablePresenter.Apply` 完成后重建脸光槽缓存。不要直接再调一次现有 `Bind`，否则可能重复造刘海代理。用一个 Rover 定向验证，读取最终脸槽 4 的属性块，检查角色转 `90°` 后前／右轴确实跟转。先看修复后的脸颈，再决定是否微调材质。
2. **让地图拥有自己的雾和调色。** 先只把 DustII 的 `SandstoneDaylight._hazeDensity` 置零做同机位 A/B。再让局内角色 Volume 只管阴影和天光，地图 Grade 独占 Bloom、色调映射和颜色调整。近景仍闷时再看砂墙的阴影下限和日照暖度。无需改核心 RP、加假补光或抬全局曝光。

## 【问题 2】第一人称眩晕、持枪和地图比例

### 确切根因

- **世界镜头偏窄。** `LocalMatch.unity:414–416` 序列化近裁剪 `0.04 m`、FOV `60°`。`LocalGame.cs:485–489` 缓存该 FOV，默认 `PlayAspect=Native`。`CharacterCamera` 在运行时把近裁剪设为 **`0.05 m`**。原生 16:9 是 **`60°V / 91.49°H`**，强制 4:3 拉伸则只有 **`75.18°H`**。按题给 CS2 基准，16:9 是 `73.74°V / 106.26°H`。同为 16:9 时，相同小角度转头在屏幕中心产生的位移，当前约大 **30%**。`ApplyAspect` 只改投影宽高比，不改真实视口尺寸。依据为 `Assets/Scripts/Presentation/Match/LocalGame.cs:113–123,485–489,867–888`。 [Unity Camera.fieldOfView](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Camera-fieldOfView.html) · [Valve 公开的 Source 宽高比换算实现](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/game/client/view.cpp)
- **本地鼠标旋转没有锁在 50 Hz，平地也没有镜头步频摇晃。** `Update` 每渲染帧消费 `<Pointer>/delta`，默认 `0.10°/输入单位`，俯仰限 `±82°`，不乘 `deltaTime`。本地相机用当帧鼠标角。位移是 20 ms 模拟步，`RenderEye(alpha)` 对上一步与当前步插值，约落后一模拟步。长帧只保留最多 `60 ms` 的模拟积压。真正可产生镜头拉扯的是眼位随实体台阶、跳跃、下蹲运动，以及眼前 **`0–8 cm`** 的偏移每帧经球扫收回。离线射击还有最高 `.58°`、约 `.12 s` 的镜头 kick，`KeyboardSeat.Decide` 同时读取含视觉 kick 的 `ViewPitch`，把上次呈现值带回了模拟输入。**联机另有明确的阶梯路径**，`RenderOnline` 直接拿 `PredictedPosition` 和快照蹲姿定位，相机没有再做本地版的 `RenderEye(alpha)` 插值。是否正是用户遇到的顿挫，仍需帧时间和联机纠偏数据。依据为 `Assets/Scripts/Infrastructure/Input/KeyboardSeat.cs:130–156`、`Assets/Scripts/Presentation/Match/LocalGame.cs:59–67,758–788,845–888`、`Assets/Scripts/Infrastructure/Physics/ArenaPawn.cs:24–31,114–148`、`Assets/Scripts/Presentation/Match/LocalGame.Online.cs:145–185`、`Assets/Scripts/Infrastructure/Networking/SeatMotionPrediction.cs:19–60`。
- **v21 已修掉枪架跟肩骨跑跳的问题，剩下的是构图和主动动作。** 未开镜时 `localEyes` 取当帧 `_camera.position`，用相机方向构造稳态握点，跳过世界分支的三轮臂长回拉。纯转身没有枪架追赶相机的低通。手臂仍从动画肩部解 IK，因此肘和袖口可能动，不能等同于枪架抖动。静止、水平、无动作时，`ember47` 的握点在相机空间约 **`(+.209, −.245, +.292) m`**，投影约 `(84.9%, −22.7%)`，在下边框之外。枪口却在 **`(60.1%, 36.0%)`**，明显更靠画面中部。坐标原点在左下。枪托参考点深度约 `1.5 cm`，在 `5 cm` 裁剪面后方。开大世界 FOV 后枪口反而更靠中心，不能靠改 FOV 顺便解决。近墙还会主动压枪 `8.2 cm`、后退 `3.6 cm`、转约 `21°`，另有枪械动作和视线 `±75°` 的枪架夹角限制。依据为 `Assets/Scripts/Presentation/Characters/AppearancePresenter.cs:233–287,331–338`、`Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:43–82,103–131,295–308`、`Assets/Scripts/Presentation/Characters/WeaponActionPose.cs:56–95`、`Assets/Content/Data/Weapons/ember47.asset:23–31`。

### 量化数据与核心代码摘录

移动参数也会放大近景掠过感。`ember47` 为 `5.50 m/s`，刀为 `6.35 m/s`，每模拟步约 `11.0–12.7 cm`。到满速的标称时间 `.14 s`，停走和反向都偏利落，反向制动配置 `.09 s`，过零还保留一个模拟步。静步／蹲走是满速的 `.51/.34`。站／蹲眼高为 **`1.62 / 1.16 m`**，`46 cm` 的升降分别用 `.16/.22 s`。站姿眼高距题给 CS2 基准只有约 `1 cm`，不应先动。依据为 `Assets/Scripts/Core/Match/SeatMovement.cs:8–21,34–80`、`Assets/Scripts/Core/Match/LocalMatch.Actions.cs:57–77`、`Assets/Content/Data/MatchRules.asset:15–29`。 [Valve 公开 Source SDK 的站姿视点与碰撞体参考](https://github.com/ValveSoftware/source-sdk-2013/blob/master/src/game/shared/gamerules.cpp)

**地图实测**从 `Assets/Content/Art/Maps/DustII/DustII.gltf/.bin` 读取可视顶点, 从同目录 `DustIISolid.gltf/.bin` 做三角切片。以 `Assets/Content/Data/Maps/DustII.asset:26–31` 的首个 T 出生点 `(20.209, 3.0964, −20.888)` 定位，以下坐标均为 Unity 世界米。FBX 静态网格复算为 Rover、Lily `1.76 m`，其余三位 `1.64 m`，含发型。局内 `_stature.localScale=Vector3.one`，站姿胶囊另为 `1.78 m`。

| T 出生街抽样 | 实测 | 角色／眼高占比 |
|---|---|---|
| 浅色卷帘门候选，`X=27.5082`，`POSITION 632`，框 `576` | 两片门各宽 `4.801 m`，门面高 **`3.224 m`**，框外高 **`3.356 m`**。碰撞切到封闭门面，不是净空 | 按门面高 `50.9–54.6% / 50.2%` |
| 对侧门体，约 `(16.21, −16.0)`，`POSITION 736` | 门体高 **`3.251 m`** | `50.4–54.1% / 49.8%` |
| 同街窄人行门，约 `(27.42, −11.38)`，`POSITION 744/768` | 门体 **`2.692 m`**、外框 **`2.773 m`** | 按门体高 `60.9–65.4% / 60.2%` |
| 路沿和通道，切片 `Z=−20.888` | 左侧路沿高出邻接路面 **`0.179 m` 碰撞／`0.192 m` 可视**。低位两路沿之间 **`6.452 m`**，含 `Clip` 后 **`5.669 m`**。`Y=4.58` 处实体墙面间 **`11.214 m`** | 低位、眼位、可走边界是三个不同量 |

`2.6924` 和 `3.2512 m` 分别正好是 `106` 和 `128` 源单位按 `0.0254` 换算。源码显示主图和碰撞保留导出尺度，`16×` 只用于远景 Horizon。按题给 `2.44 m` 人行门基准，当前角色占 `67.2–72.1%`，眼高占 `66.4%`，与基准的 `75% / 66.8%` 相比，差异主要在模型身高而非眼位。**不能拿封闭车库门代替那把人行门标尺。** 依据为 `ArtSource/Blender/dust_map.py:1,51–65,104–124`、`Assets/Editor/DustDemoImport.cs:40–71,94–114`。

<details>
<summary>核心源码原文｜相机顺序、近墙位移、握点和地图碰撞</summary>

`Assets/Scripts/Presentation/Match/LocalGame.cs` 第 845–865 行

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

`Assets/StylizedCharacters/Runtime/CharacterCamera.cs` 第 36–64 行

```csharp
        public void Present(Vector3 eye, float yaw, float pitch, Transform actor, int visibleLayers, bool orbitAllowed = true)
        {
            _camera.nearClipPlane = NearClip;
            _camera.cullingMask = visibleLayers & ~HiddenLayerMask;
            if (ThirdPerson && orbitAllowed)
            {
                var focus = eye - Vector3.up * .43f;
                var rotation = Quaternion.Euler(_pitch, _yaw, 0);
                var direction = rotation * Vector3.back;
                float range = ClearDistance(focus, direction, _distance, .11f, actor);
                _camera.transform.SetPositionAndRotation(focus + direction * range, rotation);
                return;
            }
            var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            float offset = ClearDistance(eye, forward, EyeForward, .055f, actor);
            _camera.transform.SetPositionAndRotation(eye + offset * forward, Quaternion.Euler(-pitch, yaw, 0));
        }

        private float ClearDistance(Vector3 start, Vector3 direction, float distance, float radius, Transform actor)
        {
            int count = Physics.SphereCastNonAlloc(start, radius, direction, _hits, distance,
                Physics.DefaultRaycastLayers & ~HiddenLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (actor && hit.transform.IsChildOf(actor)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - .035f));
            }
            return distance;
```

`Assets/Scripts/Presentation/Characters/WeaponGripRig.cs` 第 60–82 行

```csharp
        public void Pose(Transform body, Transform mount, WeaponDefinition weapon, Quaternion aim, bool view, float swing=0,
            WeaponActionPose action=default, Bounds? insert=null, bool localEyes=false, Vector3? eye=null)
        {
            if (!Valid || !mount || !weapon) return;
            if(weapon.Class==WeaponClass.Knife){PoseKnife(body,mount,weapon,aim,view,swing,action,localEyes,eye);return;}
            bool pistol = weapon.Class == WeaponClass.Pistol;
            var shoulders = ShoulderCenter(body, aim, localEyes, eye, out var dampingOffset);
            bool eyeAnchored = localEyes && eye.HasValue;
            var frame = eyeAnchored ? aim : body.rotation;
            var rotation = aim * (view ? Quaternion.Euler(pistol ? -3.5f : 2.6f, pistol ? -7f : -3.2f, 0) : Quaternion.identity) * Quaternion.Euler(action.Angles) * weapon.Rotation(view);
            var contact = view
                ? body.TransformPoint(new Vector3(pistol ? .185f : .264f, pistol ? -.194f : -.233f, pistol ? .39f : .320f))
                : shoulders + frame * new Vector3(pistol ? .045f : .098f, pistol ? -.105f : -.14f, 0) +
                  aim * Vector3.forward * (pistol ? .375f : .22f);
            if (!view && weapon.ShoulderPad.sqrMagnitude > .0001f)
            {
                var rightShoulder = eyeAnchored ? shoulders + frame * (Vector3.right * .14f) : _right.Shoulder.position + dampingOffset;
                contact = rightShoulder + frame * new Vector3(-.020f,-.062f,.095f) + rotation * (weapon.Grip - weapon.ShoulderPad);
            }
            if (!view) contact -= frame * (Vector3.up * WorldGripDrop);
            if (localEyes) contact += frame * new Vector3(.067f, .082f, 0);
            contact += (view ? body.rotation : aim) * (weapon.Offset(view) + action.Offset);
            mount.SetPositionAndRotation(contact - rotation * weapon.Grip, rotation);
```

`Assets/Editor/DustDemoImport.cs` 第 58–72 行

```csharp
                var staticRoot=new GameObject("Map collision");staticRoot.transform.SetParent(root.transform,false);
                var sources=new List<NavMeshBuildSource>();
                foreach (var tile in hull.GetComponentsInChildren<MeshFilter>(true))
                {
                    var go=new GameObject(tile.name);go.transform.SetParent(staticRoot.transform,false);
                    go.transform.SetPositionAndRotation(tile.transform.position,tile.transform.rotation);go.transform.localScale=tile.transform.lossyScale;
                    go.layer=tile.name.StartsWith("Clip",StringComparison.Ordinal)?2:0;
                    var collider=go.AddComponent<MeshCollider>();collider.sharedMesh=tile.sharedMesh;
                    sources.Add(new NavMeshBuildSource { shape=NavMeshBuildSourceShape.Mesh,sourceObject=tile.sharedMesh, transform=go.transform.localToWorldMatrix, area=0 });
                }
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,"Assets/Content/Prefabs/Maps/DustII.prefab");
                var settings=NavMesh.GetSettingsByIndex(0);
                settings.agentRadius=.42f;settings.agentHeight=1.72f;settings.agentClimb=.28f;settings.agentSlope=45;settings.overrideVoxelSize=true;settings.voxelSize=.10f;
                nav=NavMeshBuilder.BuildNavMeshData(settings,sources,new Bounds(new Vector3(-28,1,-5),new Vector3(152,34,156)),Vector3.zero,Quaternion.identity);
                if (!nav) throw new InvalidOperationException("导航网格烘焙失败。");
```

</details>

### 最小最干净的修复建议

1. **第一轮只改呈现。** 保持地图、`1.62 m` 眼高、碰撞体、射线和移动不变。16:9 同机位先试 `68°V / 100.35°H` 和 `73.74°V / 106.26°H`，保持鼠标角灵敏度一致。再独立调 `localEyes` 的相机空间持枪偏移，让枪身稳在右下，保留枪口、双手握点和近墙动作的现有关联。先不引入第二台相机。
2. **针对实测到的拉扯逐项处理。** 若联机平移有阶梯，给呈现眼位加插值或短纠偏，鼠标角不滤波。若只在贴墙或跨路沿时晕，分别检查 `0–8 cm` 前移量和眼位垂直变化。将视觉 kick 与模拟瞄准拆开，并验证原有弹道、掩体和枪口效果。移速留到这些 A/B 之后再判断。
3. **不对运行中地图根节点做缩放。** 用 `2.692 m` 人行门套 `2.44 m` 得到 `0.906×`，用卷帘门则得到 `0.757×`，两把标尺给不出同一个全图倍率。若以后用同一扇 CS2 门和同一条街取得多个一致的比例锚点，才在导入阶段统一变换并重烘焙，同时处理主网格、Solid/Clip、NavMesh、出生点、包点半径、路线、雷达中心与范围、光照和探针。本轮保持 1:1 资产最稳妥。

**只读验证与限制**　实际执行了 Unity MCP `editor/state`、`project/info` 读取，`rg -n` 源码核对，以及 `python -B -` 的 FBX、PNG、glTF 和碰撞数据复算。GUI 保持打开且停在 `BroadcastStation` 编辑态，资产检查工具被当前不可审批策略拦截。未进入 Play，未编译、跑测试或构建，未改仓库文件。本会话未收到那 7 张附件，因此没有把候选白门冒称为截图里的同一扇，也没有把静态计算写成实机帧时或像素实测。