using AnimeCS.Content;
using AnimeCS.Match;
using StylizedCharacters;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AnimeCS.Play
{
    internal sealed class AppearancePresenter
    {
        private readonly ContentCatalog _catalog;
        private readonly ArenaPawn _actor;
        private readonly Transform _camera;
        private readonly MatchPresentation _style;
        private GameObject _third, _worldGun;
        private CharacterRig _rig;
        private FirstPersonBody _localBody;
        private readonly ViewmodelCamera _viewmodel;
        private (Renderer renderer, ShadowCastingMode shadows)[] _heldSurfaces;
        private FirstPersonViewmodel _hands;
        private Transform _bodyModel, _modelTemplate;
        private Animator _bodyAnimator;
        private WeaponSkinDefinition _weaponSkin;
        private bool _local, _viewWeaponDirty, _scoped;
        internal bool FirstPerson => _local;
        internal bool ViewmodelVisible => _local && !_scoped && _hands?.Mount;
        internal MeshRenderer FlashRenderer => _hands?.Flash;
        internal Mesh FlashMesh => _hands?.FlashMesh;
        private ReloadInsert _worldInsert;
        private readonly FpsPresentationBank _fps = FpsPresentationBank.Load();
        private WeaponActionPose.Inertia _inertia;
        private Animator _upperAnimator;
        private float _actionClock;
        private int _actionFrame = -1, _predictedFlashFrame = -1;
        private static readonly int Reloading = Animator.StringToHash("Reloading"), ReloadPhase = Animator.StringToHash("ReloadPhase");

        internal struct ReloadInsert
        {
            private Transform _part, _hinge, _slide;
            private Quaternion _hingeRest, _restRotation;
            private Vector3 _rest, _meshCenter, _slideRest;
            private SkinnedMeshRenderer _slideShape;
            private MeshRenderer _fixedBody;
            public Bounds? Bounds;
            public ReloadInsert(Transform mount, FpsPresentationBank bank = null)
            {
                this = default;
                foreach (var child in mount.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "InspectHinge") { _hinge = child; _hingeRest = child.localRotation; }
                    if (child.name is "Slide" or "ChargingHandle") { _slide = child; _slideRest = child.localPosition; }
                    if (bank && child.name == "Body" && child.TryGetComponent<MeshFilter>(out var filter) &&
                        child.TryGetComponent<MeshRenderer>(out var body) && bank.SlidingMesh(filter.sharedMesh) is Mesh mesh)
                    {
                        var part = new GameObject("Action slide") { layer = child.gameObject.layer };
                        part.transform.SetParent(child, false);
                        _fixedBody = body;
                        _slideShape = part.AddComponent<SkinnedMeshRenderer>();
                        _slideShape.sharedMesh = mesh;
                        _slideShape.rootBone = child;
                        _slideShape.bones = new[] { child };
                        _slideShape.localBounds = mesh.bounds;
                        _slideShape.sharedMaterials = body.sharedMaterials;
                        _slideShape.shadowCastingMode = body.shadowCastingMode;
                        _slideShape.receiveShadows = body.receiveShadows;
                        _slideShape.renderingLayerMask = body.renderingLayerMask;
                        var block = new MaterialPropertyBlock();
                        for (int slot = 0; slot < mesh.subMeshCount; slot++)
                        {
                            body.GetPropertyBlock(block, slot);
                            if (!block.isEmpty) _slideShape.SetPropertyBlock(block, slot);
                        }
                        _slideShape.enabled = false;
                    }
                }
                foreach (var mesh in mount.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mesh.name != "ReloadInsert") continue;
                    _part=mesh.transform; _rest=_part.localPosition; _restRotation = _part.localRotation;
                    var b=mesh.localBounds;
                    _meshCenter = Vector3.Scale(_part.localScale, b.center);
                    var bounds=new Bounds(mount.InverseTransformPoint(_part.TransformPoint(b.center)),Vector3.zero);
                    for (int i=0;i<8;i++)
                    {
                        var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                        bounds.Encapsulate(mount.InverseTransformPoint(_part.TransformPoint(b.center+Vector3.Scale(b.extents,sign))));
                    }
                    Bounds=bounds;
                    break;
                }
            }
            public void Apply(Transform mount, Vector3 offset, float hinge = 0f, Quaternion turn = default, Vector3 slide = default)
            {
                if (_hinge) _hinge.localRotation = _hingeRest * Quaternion.Euler(hinge, 0f, 0f);
                if (_part)
                {
                    if (turn.Equals(default(Quaternion))) turn = Quaternion.identity;
                    var basis = Quaternion.Inverse(_part.parent.rotation) * mount.rotation;
                    var rotation = basis * turn * Quaternion.Inverse(basis) * _restRotation;
                    _part.localRotation = rotation;
                    _part.localPosition = _rest + _restRotation * _meshCenter - rotation * _meshCenter +
                        _part.parent.InverseTransformVector(mount.TransformVector(offset));
                }
                if (_slide) _slide.localPosition = _slideRest + _slide.parent.InverseTransformVector(mount.TransformVector(slide));
                if (_slideShape)
                {
                    float weight = Mathf.Clamp01(Mathf.Abs(slide.z) / .0654f) * 100f;
                    _slideShape.SetBlendShapeWeight(0, weight);
                    _slideShape.enabled = weight > .01f;
                    _fixedBody.enabled = !_slideShape.enabled;
                }
            }
        }
        private string _outfit, _gun, _skin;
        private Side _side;
        private bool _built, _watch;
        private float _scopeBlend;
        private Vector2 _viewingAngles;
        private int _viewingFrame = -1;
        private WeaponDefinition _equipped;
        private readonly GameObject _objectiveModel;
        private UtilityDefinition _utility;
        private const string Objective = HeldItemLibrary.ObjectiveId;
        private HeldItemActions _actions;
        private GameObject CarriedModel => _gun==Objective?_objectiveModel:_utility?_utility.Model:null;
        private Vector3 _tip;
        private GameObject _worldFlash;
        private bool _flashVisible;
        private int _lastPresentedRound = -1, _lastPresentedTick = -1, _shotFrame = -1;
        private int _predictedRound=-1,_predictedTick=-1;
        internal void PredictTrigger(int round,int tick)
        {
            _predictedRound = round;
            _predictedTick = tick;
            _predictedFlashFrame = Time.frameCount;
        }
        private Quaternion _aim;
        private Transform _mark, _stature;
        private Transform _leftForefoot, _rightForefoot;
        private float _feetWeight, _footFloorHeight, _stanceWeight;
        private float _crouchSlopeDrop;
        private bool _grounded;
        private float _bodyYaw, _lookYaw, _lookPitch, _swing;
        private int _bodyRound=-1;
        private WornItems _worn;
        private float _flinch, _obstruction;
        private WeaponActionPose _worldAction, _viewAction;
        private Quaternion _viewAim;
        private HitZone _hitZone;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex");

        // Render-only layer immediately below Local Body Hidden and Render Review.
        internal const int CharacterLayer = 29;
        public const uint CharacterFillRenderingLayer = FirstPersonVisibility.CharacterFillRenderingLayer;
        private PerObjectShadowProjector _projector;
        private bool _rasterShadow = true;
        private readonly System.Collections.Generic.List<(Renderer renderer, int slot, Color rim)> _cueSlots = new();
        private readonly System.Collections.Generic.List<(SkinnedMeshRenderer renderer, int shape)> _eyelids = new();
        private float _blinkOffset;
        private static readonly int OutlineWidth = Shader.PropertyToID("_OutlineWidth");
        private readonly MaterialPropertyBlock _cueBlock=new();
        private static readonly int FriendlyRim=Shader.PropertyToID("_RimColor");
        private bool _cueActive;
        internal void SetFriendlyCue(bool visible)
        {
            if(_cueActive==visible)return;
            _cueActive=visible;
            foreach (var (renderer, slot, rim) in _cueSlots)
            {
                renderer.GetPropertyBlock(_cueBlock, slot);
                _cueBlock.SetColor(FriendlyRim, visible ? new Color(.36f,.9f,1f,.75f) : rim);
                renderer.SetPropertyBlock(_cueBlock, slot);
            }
        }

        internal void SetRasterShadow(bool enabled)
        {
            _rasterShadow = enabled;
            if (_projector) _projector.enabled = enabled && !_local;
        }

        private void BindSurfaces(int seat)
        {
            _cueSlots.Clear();
            _eyelids.Clear();
            _cueActive = false;
            _blinkOffset = Mathf.Repeat(seat * 1.37f, 4.1f);
            foreach (var renderer in _stature.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = CharacterLayer;
                renderer.renderingLayerMask |= CharacterFillRenderingLayer;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    int blink = skin.sharedMesh.GetBlendShapeIndex("ShowcaseBlink");
                    if (blink >= 0) _eyelids.Add((skin, blink));
                }
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var mat = materials[slot];
                    if (!mat) continue;
                    renderer.GetPropertyBlock(_cueBlock, slot);
                    if (mat.HasProperty(FriendlyRim))
                        _cueSlots.Add((renderer, slot, _cueBlock.HasColor(FriendlyRim) ? _cueBlock.GetColor(FriendlyRim) : mat.GetColor(FriendlyRim)));
                    if (!mat.HasProperty(OutlineWidth)) continue;
                    _cueBlock.SetFloat(OutlineWidth, mat.GetFloat(OutlineWidth) * MatchPresentation.OutlineScale);
                    renderer.SetPropertyBlock(_cueBlock, slot);
                }
            }
            _projector = _stature.gameObject.AddComponent<PerObjectShadowProjector>();
            _projector.farPlaneScale = 4f;
            _projector.enabled = _rasterShadow;
        }

        public AppearancePresenter(ContentCatalog catalog, ArenaPawn actor, Transform camera, MatchPresentation style = null,GameObject objectiveModel=null,
            ViewmodelCamera viewmodel=null)
        { _catalog = catalog; _actor = actor; _camera = camera; _style = style; _objectiveModel=objectiveModel; _viewmodel=viewmodel; }

        private void SetLocalPerspective(bool local)
        {
            local = local && _bodyModel && _bodyAnimator;
            _localBody?.SetLocal(local);
            if (_local != local)
            {
                if (_projector) _projector.enabled = _rasterShadow && !local;
                if (_bodyAnimator) _bodyAnimator.cullingMode = local ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;
            }
            if (local)
            {
                _hands ??= new FirstPersonViewmodel(_actor.Visuals, _bodyModel, _modelTemplate, _bodyAnimator, _localBody);
                if (_viewWeaponDirty)
                {
                    var item = _equipped ? MountGun(_hands.Frame, Vector3.zero, _equipped, _weaponSkin, true)
                        : CarriedModel ? MountCarried(_hands.Frame) : null;
                    _hands.Equip(item, _equipped && item ? MakeFlash(item, true) : null, _equipped, _fps);
                    _viewWeaponDirty = false;
                }
                _hands.SetPass(_viewmodel != null && _viewmodel.Supported());
            }
            _hands?.SetVisible(local && !_scoped && _hands.Mount);
            if (_local != local || (local && _heldSurfaces == null))
            {
                if (_worldGun && _heldSurfaces == null)
                {
                    var renderers = _worldGun.GetComponentsInChildren<Renderer>(true);
                    _heldSurfaces = new (Renderer, ShadowCastingMode)[renderers.Length];
                    for (int i = 0; i < renderers.Length; i++)
                        _heldSurfaces[i] = (renderers[i], renderers[i].shadowCastingMode);
                }
                if (_heldSurfaces != null)
                    foreach (var entry in _heldSurfaces)
                        if (entry.renderer) entry.renderer.shadowCastingMode = local && entry.shadows != ShadowCastingMode.Off
                            ? ShadowCastingMode.ShadowsOnly : entry.shadows;
            }
            _local = local;
        }

        internal void SetViewingAngles(float yaw, float pitch)
        {
            _viewingAngles = new Vector2(yaw, pitch);
            _viewingFrame = Time.frameCount;
        }

        internal bool NeedsBody(in SeatView view) =>
            !_built || _outfit != view.OutfitId || _side != view.Side || !_worn.Equals(view.Worn);

        public void Present(in SeatView view, bool watch, float alpha = 0)
        {
            if (view.Health<=0) { Hide(); return; }
            _scoped = view.ScopeLevel > 0;
            if ((_watch != watch || _bodyRound != view.Match.Round) && _rig?.SecondaryMotion is { } motion && motion)
                motion.ResetMotion(preservePose: _bodyRound == view.Match.Round);
            if (_watch != watch || _bodyRound != view.Match.Round)
            {
                _inertia = default;
                _scopeBlend = watch && view.ScopeLevel > 0 ? 1f : 0f;
                _rig?.Grip?.ResetTracking();
            }
            bool lowering = _built && _gun != null && _watch == watch && _bodyRound == view.Match.Round &&
                WeaponActionPose.DrawProgress(view, alpha) < WeaponActionPose.SwapPoint;
            string id = lowering ? _gun : view.Held==HeldSlot.Utility?view.UtilityId : view.Held==HeldSlot.Objective?Objective:view.WeaponId;
            string skinId = lowering ? _skin : view.SkinId;
            bool bodyChanged = NeedsBody(view);
            bool gunChanged = !_built || _gun != id || _skin != skinId;
            if (!bodyChanged && !gunChanged)
            {
                _watch = watch;
                SetLocalPerspective(watch);
                _third.SetActive(true);
                UpdateMotion(view, alpha);
                return;
            }
            _built = true; _outfit = view.OutfitId; _gun = id; _skin = skinId; _side = view.Side; _worn=view.Worn; _watch = watch;
            var outfit = _catalog.Find<OutfitDefinition>(_outfit);
            var gun = _catalog.Find<WeaponDefinition>(_gun);
            _actions = _style && _style.heldItems ? _style.heldItems.Find(id) : null;
            _equipped = gun; _utility=_catalog.Find<UtilityDefinition>(id);
            if (gun && gunChanged)
            {
                var bounds=ArenaWorld.ModelBounds(gun.WorldModel);
                _tip=new Vector3(bounds.center.x, Mathf.Clamp(gun.Support.y+.045f,bounds.min.y,bounds.max.y),bounds.max.z);
            }
            _weaponSkin = _catalog.Find<WeaponSkinDefinition>(_skin);
            if (bodyChanged)
            {
                Release();
                Retire(_third); _worldGun = null;
                _third = NewRoot("Third person", _actor.Visuals);
                var character = outfit != null && outfit.Character != null ? outfit.Character : _catalog.Character;
                _stature=new GameObject("角色身形").transform; _stature.SetParent(_third.transform,false);
                _stature.localScale = Vector3.one;
                var body=AddVisual(character.Model,_stature,Vector3.zero);
                var animator = body ? body.GetComponentInChildren<Animator>(true) : null;
                _bodyModel = body ? body.transform : null;
                _modelTemplate = character.Model ? character.Model.transform : null;
                _bodyAnimator = animator;
                bool humanoid = animator && animator.avatar && animator.avatar.isValid && animator.isHuman;
                _leftForefoot = humanoid ? animator.GetBoneTransform(HumanBodyBones.LeftToes) ?? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
                _rightForefoot = humanoid ? animator.GetBoneTransform(HumanBodyBones.RightToes) ?? animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
                _crouchSlopeDrop = 0f;
                _rig=new CharacterRig(body,character,outfit ? outfit.PoseController : null,
                    alwaysAnimate:watch, regions:outfit ? outfit.Regions(false) : null,
                    secondaryMotionProfile:_style ? _style.secondaryMotion : null);
                var localWearables=new System.Collections.Generic.List<Renderer>();
                var localGloves=new System.Collections.Generic.List<Renderer>();
                WearablePresenter.Apply(_catalog,_worn,outfit,false,body,_rig,localWearables,localGloves);
                if (outfit != null) _rig.BindClothing(AddVisual(outfit.Model, _stature, Vector3.zero));
                var mark = AddVisual(character.Insignia(_side), _stature, Vector3.zero);
                bool followsSkin = mark && mark.GetComponentInChildren<SkinnedMeshRenderer>(true) && _rig.BindClothing(mark);
                _mark = mark && !followsSkin ? mark.transform : null;
                _rig.RefreshFaceLighting();
                _upperAnimator = null;
                if (animator && animator.runtimeAnimatorController)
                    foreach (var parameter in animator.parameters)
                        if (parameter.nameHash == Reloading) { _upperAnimator = animator; break; }
                BindSurfaces(view.Seat);
                _localBody=new FirstPersonBody(_third,outfit,localWearables,localGloves);
                if (_rig.SecondaryMotion) _rig.SecondaryMotion.SetViewCamera(_camera);
            }
            if ((bodyChanged || gunChanged) && !gun) { Retire(_worldGun); _worldGun = null; }
            if ((bodyChanged || gunChanged) && gun != null)
            {
                Retire(_worldGun);
                bool socket = _rig.WeaponSocket != null && _rig.Grip?.Valid != true;
                _worldGun = MountGun(socket ? _rig.WeaponSocket : _third.transform,
                    socket ? Vector3.down * WeaponGripRig.WorldGripDrop : new Vector3(0.24f, 1.09f, 0.2f), gun, _weaponSkin, false);
                _worldInsert=new ReloadInsert(_worldGun.transform, _fps);
                _worldFlash=MakeFlash(_worldGun,false);
            }
            if((bodyChanged || gunChanged) && CarriedModel)
            {
                _worldGun=MountCarried(_third.transform);
                _worldInsert=default; _worldFlash=null;
            }
            _heldSurfaces = null;
            _viewWeaponDirty = true;
            _actor.Visuals.gameObject.SetActive(view.Health > 0);
            SetLocalPerspective(watch);
            _third.SetActive(true);
            UpdateMotion(view, alpha);
        }

        private GameObject MountCarried(Transform parent)
        {
            var mount=NewRoot(_utility?_utility.DisplayName:"手持目标包",parent);
            AddVisual(CarriedModel,mount.transform,Vector3.zero);mount.SetActive(true);return mount;
        }

        private void UpdateMotion(in SeatView view, float alpha)
        {
            float feetHeight = _actor.RenderFeet(alpha).y;
            _footFloorHeight = feetHeight - _actor.GroundSkin;
            _grounded = view.Motion.Grounded;
            bool viewing = _watch && _viewingFrame == Time.frameCount;
            float yaw = viewing ? _viewingAngles.x : view.Yaw;
            float pitch = viewing ? _viewingAngles.y : view.Pitch;
            _feetWeight=view.Motion.Grounded ? 1f-Mathf.InverseLerp(.12f,1.5f,view.Motion.Velocity.magnitude) : 0f;
            _stanceWeight = _grounded ? (1f - view.Motion.Crouch) * _feetWeight : 0f;
            float scale = _style ? _style.handlingMotion : 1f;
            if (_actionFrame != Time.frameCount)
            {
                _actionFrame = Time.frameCount;
                if (!view.Match.Paused)
                {
                    _actionClock += Time.unscaledDeltaTime;
                    float acquire = _equipped ? _equipped.Optics?.acquireSeconds ?? .15f : .15f;
                    _scopeBlend = Mathf.MoveTowards(_scopeBlend, _watch && view.ScopeLevel > 0 ? 1f : 0f,
                        Time.unscaledDeltaTime / Mathf.Max(.02f, acquire));
                }
            }
            _worldAction = WeaponActionPose.Sample(view, _equipped, alpha, false, scale, _actions, _fps, _actionClock);
            if (_local) _viewAction = WeaponActionPose.Sample(view, _equipped, alpha, true, scale, _actions, _fps, _actionClock);
            if (_local && _equipped && _equipped.Class != WeaponClass.Knife && !view.Match.Paused)
                _inertia.Apply(ref _viewAction, yaw, pitch,
                    view.Motion.Velocity, _equipped.RunSpeed, view.ScopeLevel > 0 ? .08f : 1f, Time.unscaledDeltaTime);
            if (_upperAnimator && _upperAnimator.isActiveAndEnabled)
            {
                bool reload = _equipped && view.ReloadEnd > view.ReloadStart &&
                    view.Match.Tick >= view.ReloadStart && view.Match.Tick < view.ReloadEnd;
                _upperAnimator.SetBool(Reloading, reload);
                if (reload) _upperAnimator.SetFloat(ReloadPhase, Mathf.InverseLerp(view.ReloadStart, view.ReloadEnd, view.Match.Tick + alpha));
            }
            // Several simulation ticks can elapse between rendered frames.
            if (_lastPresentedRound == view.Match.Round && view.LastShotTick > _lastPresentedTick)
                _shotFrame = Time.frameCount;
            _lastPresentedRound = view.Match.Round;
            _lastPresentedTick = view.Match.Tick;
            _flashVisible = _equipped && !_equipped.Suppressed && _equipped.Class != WeaponClass.Knife && view.Health > 0 &&
                view.LastShotTick >= 0 && (_shotFrame == Time.frameCount || view.Match.Tick + alpha - view.LastShotTick < 2.5f);
            bool predicted=_watch && view.Health>0 && _predictedRound==view.Match.Round && (_predictedFlashFrame == Time.frameCount || _predictedTick == view.Match.Tick+1);
            if (predicted && _equipped && !_equipped.Suppressed && _equipped.Class != WeaponClass.Knife)
            {
                _flashVisible = true;
                _viewAction.Offset += Vector3.back * .014f;
            }
            if (_worldFlash) _worldFlash.SetActive(!_local && _flashVisible);
            if (_local && _equipped && view.Health > 0 && view.ScopeLevel==0)
            {
                bool compact = _equipped.Class is WeaponClass.Pistol or WeaponClass.Knife;
                float reach = compact ? .61f : .92f;
                var forward = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                float close = Physics.SphereCast(_camera.position,.055f,forward,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    ? 1f-Mathf.InverseLerp(.22f,reach,hit.distance) : 0;
                _obstruction = Mathf.MoveTowards(_obstruction, close, Time.unscaledDeltaTime * 9f);
                _viewAction.Offset += new Vector3(.015f,-.082f,-.036f)*_obstruction;
                _viewAction.Angles += new Vector3(21,compact ? -10f : 3f,-9)*_obstruction;
            }
            else _obstruction = 0;
            float speed = _equipped != null ? _equipped.RunSpeed : 6f;
            float age = (view.Match.Tick - view.LastHitTick) * SeatMovement.StepTime;
            float t = _style ? Mathf.Clamp01(age / Mathf.Max(.03f,_style.flinchSeconds)) : 1;
            _flinch = _style && _style.hitReaction ? Mathf.Sin(Mathf.PI*Mathf.Sqrt(t))*(1-t)*_style.flinchDegrees : 0;
            _hitZone = view.LastHitZone;
            _rig?.Animate(view, speed, alpha, _watch ? yaw : (float?)null);
            float shotPhase = _style ? Mathf.Clamp01((view.Match.Tick-view.LastShotTick)*SeatMovement.StepTime /
                Mathf.Max(.04f,_style.shotReturnSeconds)) : 1;
            float kick = _style ? (1-shotPhase)*(1-shotPhase)*_style.shotLiftDegrees : 0;
            int tick=view.Match.Tick;
            _bodyYaw=_rig?.BodyYaw ?? view.Yaw;
            _lookYaw=_rig?.WaistYaw ?? 0;
            _lookPitch=pitch;_bodyRound=view.Match.Round;
            if(_third)
            {
                _third.transform.rotation=Quaternion.Euler(0,_bodyYaw,0);
                _third.transform.position=_actor.RenderFeet(alpha);
            }
            bool knife=_equipped && _equipped.Class==WeaponClass.Knife;
            _swing=knife && _actions?.Attack(view.LastMelee) == null ? Mathf.Sin(Mathf.PI*Mathf.Clamp01((tick-view.LastShotTick)*SeatMovement.StepTime/.30f)) : 0;
            if(knife)kick=0;
            _aim = Quaternion.Euler(-Mathf.Clamp(pitch+kick,-75,75), yaw, 0);
            _viewAim = Quaternion.Euler(-pitch, yaw, 0);
        }

        private float SlopeDropAt(Transform foot)
        {
            if (!foot) return 0f;
            var origin = foot.position;
            origin.y = _footFloorHeight + .18f;
            if (!PhysicsFootSurface.Shared.TryFind(origin, .36f, out var contact, out var normal) ||
                normal.y < .65f || normal.y >= .9999f) return 0f;
            return Mathf.Clamp(_footFloorHeight - contact.y, 0f, .09f);
        }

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
                    // Standing reserves reach at the pelvis. Crouching keeps its authored pelvis pose
                    // and places the visual root against the terrain under the forefeet.
                    float crouchContact = _feetWeight - _stanceWeight;
                    if (crouchContact > 0f)
                    {
                        float drop = Mathf.Max(SlopeDropAt(_leftForefoot), SlopeDropAt(_rightForefoot));
                        _crouchSlopeDrop = Mathf.Lerp(_crouchSlopeDrop, drop, 1f - Mathf.Exp(-24f * Time.deltaTime));
                    }
                    else _crouchSlopeDrop = 0f;
                    _stature.localPosition = Vector3.up * (floor - sole - _crouchSlopeDrop * crouchContact);
                }
                _rig.FitGround(PhysicsFootSurface.Shared, _footFloorHeight, _grounded);
                _rig.Flinch(_flinch,_hitZone);
                if (_worldGun)
                {
                    _worldInsert.Apply(_worldGun.transform, _worldAction.InsertOffset, _worldAction.Hinge, _worldAction.InsertRotation, _worldAction.SlideOffset);
                    if(_gun==Objective && _rig.Grip?.Valid==true)_rig.Grip.PoseDevice(basis,_worldGun.transform,_aim,false,_worldAction);
                    else if(_utility && _rig.Grip?.Valid==true)_rig.Grip.PoseKnife(basis,_worldGun.transform,null,_aim,false,0,_worldAction);
                    else if (_rig.Grip?.Valid==true)
                        _rig.Grip.Pose(basis,_worldGun.transform,_equipped,_aim,false,_swing,_worldAction,_worldInsert.Bounds);
                }
                if (_mark && _rig.Chest)
                {
                    _mark.localScale = Vector3.one*.73f;
                    _mark.position = _rig.Chest.position + basis.up*(.11f-1.28f*.73f);
                }
            }
            if (_worldGun != null && _worldGun.activeInHierarchy && _rig.Grip?.Valid != true && _rig.AimFromHand && _equipped != null)
                _worldGun.transform.rotation = _aim * _equipped.Rotation(false);
            if (_local)
                _hands.Pose(_camera.position, _viewAim, _equipped, _gun == Objective, _swing, _viewAction,
                    Mathf.SmoothStep(0f, 1f, _scopeBlend), _flashVisible);
            _localBody?.SyncShadows();
        }

        public Vector3 LabelAnchor(float alpha) => _rig?.Head && _third && _third.activeInHierarchy
            ? _rig.Head.position+Vector3.up*.26f : _actor.RenderEye(alpha)+Vector3.up*.24f;

        private Vector3 Tip(bool view) => _equipped.Muzzle(view)!=Vector3.zero ? _equipped.Muzzle(view) : _tip;
        private GameObject MakeFlash(GameObject mount,bool view)
        {
            if (!_style || !_style.muzzleMaterial || _equipped.Suppressed || _equipped.Class==WeaponClass.Knife) return null;
            var flash=NewRoot("枪口火光",mount.transform); flash.transform.localPosition=Tip(view);
            flash.transform.localScale=Vector3.one*(_equipped.Class==WeaponClass.Pistol?.075f:.106f);
            flash.AddComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer=flash.AddComponent<MeshRenderer>(); renderer.sharedMaterial=_style.muzzleMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows=false;
            return flash;
        }

        public Vector3? Muzzle()
        {
            var mount = _local ? _hands.Mount : _worldGun ? _worldGun.transform : null;
            return _equipped && _equipped.Class != WeaponClass.Knife && mount && (_local || mount.gameObject.activeInHierarchy)
                ? mount.TransformPoint(Tip(_local)) : (Vector3?)null;
        }
        public void BeforeAnimation()
        {
            _rig?.RestoreHitPose();
            _rig?.RestoreFootPose();
        }
        public void Hide()
        {
            SetFriendlyCue(false);
            SetLocalPerspective(false);
            if (_third && _third.activeSelf)
            {
                BeforeAnimation();
                _rig?.Grip?.ResetTracking();
                _inertia = default;
                _scopeBlend = 0f;
                _third.SetActive(false);
            }
        }

        public void Release()
        {
            if (_third) BeforeAnimation();
            SetLocalPerspective(false);
            _hands?.Release();
            _hands = null;
            _localBody?.Release();
        }

        internal static GameObject MountGun(Transform parent, Vector3 anchor, WeaponDefinition gun, WeaponSkinDefinition skin, bool firstPerson)
        {
            var mount = NewRoot("Weapon", parent);
            mount.transform.localPosition = anchor + gun.Offset(firstPerson);
            mount.transform.localRotation = gun.Rotation(firstPerson);
            ApplySkin(AddVisual(gun.PosedModel(firstPerson), mount.transform, Vector3.zero), gun, skin);
            mount.SetActive(true);
            return mount;
        }

        internal static GameObject NewRoot(string name, Transform parent)
        {
            var root = new GameObject(name);
            root.SetActive(false); root.transform.SetParent(parent, false);
            return root;
        }

        internal static GameObject AddVisual(GameObject source, Transform parent, Vector3 localPosition)
        {
            if (source == null) return null;
            // Caller keeps the parent inactive until imported presentation components have been isolated.
            var copy = Object.Instantiate(source, parent, false);
            copy.transform.localPosition += localPosition;
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var rigidbody in copy.GetComponentsInChildren<Rigidbody>(true))
            { rigidbody.isKinematic = true; rigidbody.detectCollisions = false; }
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null && !StylizedCharacters.HumanoidSecondaryMotion.IsVisualBehaviour(script)) script.enabled = false;
            foreach (var camera in copy.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var sourceAudio in copy.GetComponentsInChildren<AudioSource>(true)) sourceAudio.enabled = false;
            foreach (var listener in copy.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.applyRootMotion = false;
            return copy;
        }

        internal static void ApplySkin(GameObject model, WeaponDefinition definition, WeaponSkinDefinition skin)
        {
            if (!skin && definition) skin = definition.DefaultSkin;
            if (model == null || skin == null || skin.Weapon != definition) return;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                int slot = skin.MaterialSlot;
                var materials = renderer.sharedMaterials;
                if (slot >= materials.Length) continue;
                if (skin.Material != null) { materials[slot] = skin.Material; renderer.sharedMaterials = materials; }
                if (skin.Texture == null) continue;
                renderer.GetPropertyBlock(block, slot);
                block.SetTexture(BaseMap, skin.Texture); block.SetTexture(MainTex, skin.Texture);
                renderer.SetPropertyBlock(block, slot);
            }
        }
        internal static void Retire(GameObject obj)
        {
            if (obj == null) return;
            obj.SetActive(false); Object.Destroy(obj);
        }
    }
}
