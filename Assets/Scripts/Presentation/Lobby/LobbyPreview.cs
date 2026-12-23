using System;
using System.Collections.Generic;
using AnimeCS.Content;
using AnimeCS.Match;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AnimeCS.Play
{
    [Serializable]
    public struct LobbyMember
    {
        public string outfitId, weaponId, skinId, displayId;
        public WornItems worn;
        public bool unarmed;
        public LobbyMember(string outfit, string weapon = null, string skin = null, WornItems worn=default,string displayId=null,bool unarmed=false)
        { outfitId = outfit; weaponId = weapon; skinId = skin; this.worn=worn; this.displayId=displayId;this.unarmed=unarmed; }
    }

    internal sealed class LobbyPreview
    {
        private OutfitDefinition PreviewOutfit(LobbyMember member)
        {
            var item=_catalog.Find<OutfitDefinition>(member.outfitId);
            return item && !item.Archived && item.Character && !item.Character.Archived ? item : _catalog.Outfit;
        }

        private readonly GameObject _stage;
        private readonly Transform _members, _backdrop;
        private readonly Renderer _backdropRenderer;
        private readonly MaterialPropertyBlock _backdropProperties;
        private readonly MaterialPropertyBlock _surfaceProperties = new();
        private static readonly int Workbench = Shader.PropertyToID("_Workbench");
        private readonly Camera _camera;
        private readonly Volume _volume;
        private readonly VolumeProfile _profile;
        private readonly Light _sceneSun;
        private Quaternion _sunRotation;
        private Color _sunColor;
        private float _sunIntensity, _sunDiameter;
        private readonly MatchPresentation _style;
        private readonly ContentCatalog _catalog;
        private readonly float _matchFov, _matchFar;
        private readonly List<Avatar> _party = new List<Avatar>(MatchFormat.TeamSize);
        private float _rotation, _stageCenter = .50f, _itemAngle;
        private Transform _itemPivot;
        private Bounds _itemBounds;
        private bool _inspection, _showcase, _equipmentFraming;
        private GameObject _sleeves;
        private CharacterRig _hands;
        private Transform _held;
        private LobbyMember _sample;
        public int Count => _party.Count;

        public LobbyPreview(Transform owner, Camera camera, MatchPresentation style, ContentCatalog catalog, Light sceneSun)
        {
            _camera = camera; _style = style; _catalog = catalog;
            _sceneSun = sceneSun;
            _matchFov = camera.fieldOfView; _matchFar = camera.farClipPlane;
            _stage = AppearancePresenter.NewRoot("队伍大厅",owner);
            _stage.transform.position = new Vector3(2000, 0, 0);
            _stage.layer = owner.gameObject.layer;
            _volume = _stage.AddComponent<Volume>();
            _volume.enabled = false;
            _volume.isGlobal = true;
            _volume.priority = 20f;
            _volume.sharedProfile = style.renderReviewGrade;
            _profile = _volume.profile;
            if (_profile.TryGet<Bloom>(out var bloom))
            {
                bloom.threshold.Override(.89f);
                bloom.intensity.Override(.25f);
            }
            if (!_profile.TryGet<VisualSky>(out var sky)) sky = _profile.Add<VisualSky>(true);
            sky.skyType.Override(SkyType.Gradient);
            if (!_profile.TryGet<GradientSky>(out var gradient)) gradient = _profile.Add<GradientSky>(true);
            gradient.skyIntensityMode.Override(SkyIntensityMode.Exposure);
            gradient.exposure.Override(-.52f);
            gradient.top.Override(new Color(.64f, .78f, .87f));
            gradient.middle.Override(new Color(.87f, .84f, .78f));
            gradient.bottom.Override(new Color(.67f, .63f, .58f));
            if (style.lobbyBackdrop)
            {
                _backdrop = CreatePlane("晴空中庭背景", _stage.transform, style.lobbyBackdrop);
                _backdropRenderer = _backdrop.GetComponent<Renderer>();
                _backdropProperties = new MaterialPropertyBlock();
            }
            else if (style.lobbySet) AppearancePresenter.AddVisual(style.lobbySet,_stage.transform,Vector3.zero);
            _members = new GameObject("Party").transform;
            _members.SetParent(_stage.transform, false);
            var bounce = new GameObject("Sky bounce").AddComponent<Light>();
            bounce.transform.SetParent(_stage.transform, false);
            bounce.type = LightType.Directional;
            bounce.transform.localRotation = Quaternion.Euler(40f, 325f, 0f);
            bounce.color = new Color(.86f, .93f, 1f);
            bounce.intensity = 1.08f;
            bounce.shadows = LightShadows.None;
            Light("人物补光", new Vector3(2.4f,2.0f,2.6f), new Color(.88f,.93f,1), 1.22f,9, .09f,.12f);
            Light("背景轮廓光",new Vector3(.4f,2.6f,-2.3f),new Color(.86f,.92f,1),1.55f,10, 0f,1f);
        }

        internal void SetLighting(bool active)
        {
            if (_volume.enabled == active) return;
            _volume.enabled = active;
            if (!_sceneSun) return;
            var lightData = _sceneSun.GetUniversalAdditionalLightData();
            if (active)
            {
                _sunRotation = _sceneSun.transform.rotation;
                _sunColor = _sceneSun.color;
                _sunIntensity = _sceneSun.intensity;
                _sunDiameter = lightData.angularDiameter;
                _sceneSun.transform.rotation = Quaternion.Euler(30f, 146f, 0f);
                _sceneSun.color = new Color(1f, .985f, .965f);
                _sceneSun.intensity = 1.52f;
                lightData.angularDiameter = 2.2f;
            }
            else
            {
                _sceneSun.transform.rotation = _sunRotation;
                _sceneSun.color = _sunColor;
                _sceneSun.intensity = _sunIntensity;
                lightData.angularDiameter = _sunDiameter;
            }
        }

        internal void Dispose()
        {
            if (_volume) SetLighting(false);
            if (!_profile) return;
            foreach (var effect in _profile.components) UnityEngine.Object.Destroy(effect);
            UnityEngine.Object.Destroy(_profile);
        }

        static Transform CreatePlane(string name,Transform parent,Material material)
        {
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name=name; quad.transform.SetParent(parent,false);
            var collider=quad.GetComponent<Collider>();collider.enabled=false;
            UnityEngine.Object.Destroy(collider);
            var renderer=quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return quad.transform;
        }

        void FrameBackdrop()
        {
            if (!_backdrop) return;
            const float distance=36f;
            float viewportHeight=2*distance*Mathf.Tan(_camera.fieldOfView*.5f*Mathf.Deg2Rad);
            var texture=_style.lobbyBackdrop.mainTexture;
            float aspect=texture ? (float)texture.width/texture.height : 1.778f;
            float height=Mathf.Max(viewportHeight,viewportHeight*_camera.aspect/aspect);
            _backdrop.localScale=new Vector3(height*aspect,height,1);
            var eye=_camera.transform;
            _backdrop.SetPositionAndRotation(eye.position+eye.forward*distance,eye.rotation);
        }

        public bool NamePosition(int index,out Vector2 viewport)
        {
            viewport=default;
            if ((uint)index>=_party.Count || !_stage.activeSelf) return false;
            var point=_camera.WorldToViewportPoint(_party[index].root.transform.position);
            viewport=new Vector2(point.x,point.y-.009f);
            return point.z>0;
        }

        private void Light(string name, Vector3 position, Color color, float intensity, float range, float diffuse, float rim)
        {
            var lamp = new GameObject(name).AddComponent<Light>();
            lamp.transform.SetParent(_stage.transform,false);
            lamp.transform.localPosition = position;
            lamp.type = LightType.Point; lamp.color=color; lamp.intensity=intensity; lamp.range=range;
            var data = lamp.GetUniversalAdditionalLightData();
            data.baseContribution = diffuse;
            data.rimContribution = rim;
            data.outlineContribution = 0f;
        }

        public void Show(LobbyMember self, IReadOnlyList<LobbyMember> teammates)
        {
            ClearItem();
            _stage.SetActive(true);
            SetLighting(true);
            int count = 1 + Mathf.Min(MatchFormat.TeamSize - 1, teammates.Count);
            for (int i=_party.Count-1; i>=count; i--)
            { AppearancePresenter.Retire(_party[i].root); _party.RemoveAt(i); }
            for (int i=0; i<count; i++)
            {
                var member = i==0 ? self : teammates[i-1];
                if (i==_party.Count) _party.Add(Build(member));
                else if (!_party[i].member.Equals(member))
                { AppearancePresenter.Retire(_party[i].root); _party[i]=Build(member); }
                int column = (i+1)/2 * (i%2==0 ? 1 : -1);
                var avatar = _party[i].root.transform;
                avatar.localPosition = new Vector3(column*.91f,.008f,-Mathf.Abs(column)*.28f);
                avatar.localRotation = Quaternion.Euler(0, (member.unarmed ? 4 : -15) + (i==0 ? _rotation : column*6), 0);
            }
            Frame();
        }

        public void SetInspection(bool first)
        {
            _inspection=first;_members.gameObject.SetActive(!first);
            if(_sleeves)_sleeves.SetActive(first);
            if(!first || _party.Count==0)return;
            var self=_party[0];var member=self.member;
            if(_sleeves && _sample.Equals(member))return;
            AppearancePresenter.Retire(_sleeves);
            _sample=member;var outfit=PreviewOutfit(member);
            _sleeves=AppearancePresenter.NewRoot("衣柜第一人称",_camera.transform);
            var model=AppearancePresenter.AddVisual(outfit.ViewRig,_sleeves.transform,Vector3.down*1.60f);
            _hands=model ? new CharacterRig(model,outfit.Character) : null;
            if(model)
            {
                WearablePresenter.Apply(_catalog,member.worn,outfit,true,model,_hands);
                _hands.RefreshFaceLighting();
            }
            else AppearancePresenter.AddVisual(outfit.ViewArms(self.gun?.Class==WeaponClass.Pistol),_sleeves.transform,Vector3.zero);
            _held=self.gun ? AppearancePresenter.MountGun(_sleeves.transform,new Vector3(.18f,-.19f,.39f),self.gun,_catalog.Find<WeaponSkinDefinition>(member.skinId),true).transform : null;
            _sleeves.SetActive(true);
        }
        public void SetPageFraming(float center, bool showcase = false, bool equipment = false)
        {
            _stageCenter = center;
            _equipmentFraming = equipment;
            if (_showcase != showcase && _backdropRenderer)
            {
                _backdropRenderer.GetPropertyBlock(_backdropProperties);
                _backdropProperties.SetFloat(Workbench, showcase ? 1f : 0f);
                _backdropRenderer.SetPropertyBlock(_backdropProperties);
            }
            _showcase = showcase;
            Frame();
        }
        public void ClearItem()
        {
            if (_itemPivot) AppearancePresenter.Retire(_itemPivot.gameObject);
            _itemPivot=null;
        }

        public void ShowItem(ContentDefinition item)
        {
            ClearItem(); SetInspection(false);
            var skin=item as WeaponSkinDefinition;
            var gun=skin ? skin.Weapon : item as WeaponDefinition;
            var source=gun ? gun.WorldModel : (item as UtilityDefinition)?.Model;
            if (!source) return;
            _members.gameObject.SetActive(false);
            _itemPivot=AppearancePresenter.NewRoot("库存检视",_camera.transform).transform;
            _itemBounds=ArenaWorld.ModelBounds(source);
            var model=AppearancePresenter.AddVisual(source,_itemPivot,-_itemBounds.center);
            if(gun) AppearancePresenter.ApplySkin(model,gun,skin);
            _itemAngle=72f; _itemPivot.gameObject.SetActive(true); Frame();
        }

        public void Rotate(float degrees)
        {
            if(_itemPivot) { _itemAngle=Mathf.Repeat(_itemAngle+degrees,360); return; }
            _rotation = Mathf.Repeat(_rotation+degrees+180,360)-180;
            if (_party.Count>0) _party[0].root.transform.localRotation=Quaternion.Euler(0,(_party[0].member.unarmed?4:-15)+_rotation,0);
        }

        public void Hide()
        {
            SetLighting(false);
            ClearItem();SetInspection(false);_stage.SetActive(false); _camera.fieldOfView=_matchFov; _camera.farClipPlane=_matchFar;
        }

        public void BeforeAnimation()
        {
            foreach (var entry in _party) entry.rig.RestoreFootPose();
        }

        public void Present()
        {
            Frame();
            if(_inspection && _hands?.Grip?.Valid==true && _held){_hands.Grip.Pose(_sleeves.transform,_held,_party[0].gun,_sleeves.transform.rotation,true);return;}
            for (int i = 0; i < _party.Count; i++)
            {
                var entry = _party[i];
                entry.rig.Blink(Time.time + i * 1.37f);
                entry.rig.RelaxStance(1);
                if (entry.member.unarmed) { entry.rig.Grip?.RestAtSides(entry.root.transform); continue; }
                if (entry.rig.Grip?.Valid != true || !entry.mount) continue;
                var root = entry.root.transform;
                // A relaxed, angled-away display pose shows the finish and keeps the face visible.
                var aim = root.rotation * Quaternion.Euler(18,-19,-6);
                entry.rig.Grip.Pose(root,entry.mount,entry.gun,aim,false);
            }
        }

        private void Frame()
        {
            if(_itemPivot)
            {
                _camera.fieldOfView=29f; _camera.farClipPlane=42;
                _camera.transform.SetPositionAndRotation(_stage.transform.position+new Vector3(.4f,1.45f,2.7f),Quaternion.Euler(0,178,0));
                const float itemDistance=.98f;
                float itemHalfHeight=itemDistance*Mathf.Tan(.5f*_camera.fieldOfView*Mathf.Deg2Rad);
                var size=_itemBounds.size;
                float horizontal=Mathf.Sqrt(size.x*size.x+size.z*size.z);
                float fitWidth=1.20f*itemHalfHeight*_camera.aspect/Mathf.Max(.01f,horizontal);
                float fitHeight=1.30f*itemHalfHeight/Mathf.Max(.01f,size.y+.24f*horizontal);
                _itemPivot.localScale=Vector3.one*Mathf.Min(fitWidth,fitHeight);
                _itemPivot.localPosition=new Vector3(.16f*itemHalfHeight*_camera.aspect,-.025f,itemDistance);
                _itemPivot.localRotation=Quaternion.Euler(-9,_itemAngle,-7); FrameBackdrop();
                return;
            }
            if(_inspection)
            {
                _camera.fieldOfView=_matchFov;_camera.farClipPlane=42;
                _camera.transform.SetPositionAndRotation(_stage.transform.position+new Vector3(.4f,1.58f,2.7f),Quaternion.Euler(0,178,0));FrameBackdrop();return;
            }
            float fov = _style.lobbyFieldOfView;
            float halfHeight = _equipmentFraming ? 1.27f : 1.12f;
            float neededWidth = (.65f + Mathf.Floor(_party.Count*.5f)*.91f) / .74f;
            halfHeight = Mathf.Max(halfHeight,neededWidth/Mathf.Max(.5f,_camera.aspect));
            float distance = halfHeight / Mathf.Tan(.5f*fov*Mathf.Deg2Rad);
            var focus = _stage.transform.position + new Vector3((_stageCenter-.5f)*2f*halfHeight*_camera.aspect,
                _equipmentFraming ? 1.03f : .93f,0);
            var eye = focus + new Vector3(.13f*distance,.25f,distance);
            _camera.fieldOfView=fov; _camera.farClipPlane=42;
            _camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(focus-eye,Vector3.up));
            FrameBackdrop();
        }

        private Avatar Build(LobbyMember member)
        {
            var outfit = PreviewOutfit(member);
            var character = outfit.Character ? outfit.Character : _catalog.Character;
            var gun = member.unarmed ? null : _catalog.Find<WeaponDefinition>(member.weaponId) ?? _style.lobbyWeapon;
            var root = AppearancePresenter.NewRoot(outfit.DisplayName,_members);
            if (_style.lobbyContactShadow)
            {
                var shadow=CreatePlane("脚下柔影",root.transform,_style.lobbyContactShadow);
                shadow.localRotation=Quaternion.Euler(90,0,0);
                shadow.localScale=new Vector3(1.05f,.52f,1);
            }
            var body=AppearancePresenter.AddVisual(character.Model,root.transform,Vector3.zero);
            var rig=new CharacterRig(body,character,outfit.PoseController, alwaysAnimate:false, regions:null,
                secondaryMotionProfile:_style.secondaryMotion);
            WearablePresenter.Apply(_catalog,member.worn,outfit,false,body,rig);
            rig.BindClothing(AppearancePresenter.AddVisual(outfit.Model,root.transform,Vector3.zero));
            rig.RefreshFaceLighting();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = skin.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var material = materials[slot];
                    if (!material || !material.HasProperty("_OutlineWidth")) continue;
                    skin.GetPropertyBlock(_surfaceProperties, slot);
                    _surfaceProperties.SetFloat("_OutlineWidth", material.GetFloat("_OutlineWidth") * MatchPresentation.OutlineScale);
                    skin.SetPropertyBlock(_surfaceProperties, slot);
                }
            }
            Transform mount = null;
            if (gun)
            {
                bool stick = rig.Grip?.Valid != true && rig.WeaponSocket;
                mount = AppearancePresenter.MountGun(stick ? rig.WeaponSocket : root.transform,
                    stick || rig.Grip?.Valid == true ? Vector3.zero : new Vector3(.18f,1.12f,.22f),
                    gun,_catalog.Find<WeaponSkinDefinition>(member.skinId),false).transform;
            }
            var projector = root.AddComponent<PerObjectShadowProjector>();
            projector.farPlaneScale = 4f;
            root.SetActive(true);
            return new Avatar { member=member, root=root, rig=rig, mount=mount, gun=gun };
        }

        private sealed class Avatar
        {
            public LobbyMember member;
            public GameObject root;
            public CharacterRig rig;
            public Transform mount;
            public WeaponDefinition gun;
        }
    }
}
