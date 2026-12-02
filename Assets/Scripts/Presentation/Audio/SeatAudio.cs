using System;
using AnimeCS.Match;
using AnimeCS.Content;
using UnityEngine;

namespace AnimeCS.Play
{
    [Serializable]
    public sealed class MatchAudioClips
    {
        [InspectorName("脚步（含回声片前三声）")] public AudioClip step;
        [InspectorName("灰盒枪声")] public AudioClip shot;
        [InspectorName("道具生效")] public AudioClip utility;
        [InspectorName("回声片尾音")] public AudioClip echoTail;
        [InspectorName("开始安装 / 拆除")] public AudioClip objective;
        public AudioClip devicePulse, deviceBurst;
    }

    // Cache native object names and triangle ranges once when the map opens.
    internal sealed class FootstepSurfaces
    {
        private struct Surface
        {
            internal FootstepSurface material;
            internal FootstepSurface[] slots;
            internal int[] ends;
        }
        private readonly System.Collections.Generic.Dictionary<Collider, Surface> _surfaces = new();

        internal FootstepSurfaces()
        {
            foreach (var collider in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (collider.isTrigger || collider is CharacterController) continue;
                var material = collider.sharedMaterial;
                var surface = new Surface { material = Classify(material ? material.name : null) };
                var renderer = collider.GetComponent<Renderer>();
                if (surface.material == FootstepSurface.Default && renderer && renderer.sharedMaterial)
                    surface.material = Classify(renderer.sharedMaterial.name);
                for (var t = collider.transform; t && surface.material == FootstepSurface.Default; t = t.parent)
                    surface.material = Classify(t.name);
                if (renderer && collider is MeshCollider meshCollider && meshCollider.sharedMesh is Mesh mesh && mesh.subMeshCount > 1)
                {
                    var materials = renderer.sharedMaterials;
                    int count = Mathf.Min(materials.Length, mesh.subMeshCount);
                    surface.ends = new int[count];
                    surface.slots = new FootstepSurface[count];
                    int triangles = 0;
                    for (int i = 0; i < count; i++)
                    {
                        triangles += (int)mesh.GetIndexCount(i) / 3;
                        surface.ends[i] = triangles;
                        surface.slots[i] = materials[i] ? Classify(materials[i].name) : FootstepSurface.Default;
                    }
                }
                _surfaces.Add(collider, surface);
            }
        }

        internal FootstepSurface At(Vector3 feet)
        {
            if (!Physics.Raycast(feet + Vector3.up * .25f, Vector3.down, out var hit, .8f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !_surfaces.TryGetValue(hit.collider, out var surface))
                return FootstepSurface.Default;
            if (hit.triangleIndex >= 0 && surface.ends != null)
                for (int i = 0; i < surface.ends.Length; i++)
                    if (hit.triangleIndex < surface.ends[i])
                        return surface.slots[i] == FootstepSurface.Default ? surface.material : surface.slots[i];
            return surface.material;
        }

        private static FootstepSurface Classify(string name)
        {
            if (string.IsNullOrEmpty(name)) return FootstepSurface.Default;
            bool Has(string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("wood") || Has("plank") || Has("crate") || Has("timber") || Has("木")) return FootstepSurface.Wood;
            if (Has("metal") || Has("steel") || Has("grate") || Has("iron") || Has("金属") || Has("铁")) return FootstepSurface.Metal;
            if (Has("stone") || Has("brick") || Has("slate") || Has("paver") || Has("石") || Has("砖")) return FootstepSurface.Stone;
            if (Has("concrete") || Has("cement") || Has("混凝土") || Has("水泥")) return FootstepSurface.Concrete;
            return FootstepSurface.Default;
        }
    }

    internal sealed class SeatAudio : IDisposable
    {
        private struct Casing { internal double at; internal float pan; }
        private struct Prediction { internal int tick, after, sequence; internal string item; }
        private readonly AudioSource[] _voices = new AudioSource[24];
        private readonly Casing[] _casings = new Casing[32];
        private readonly Prediction[] _predictions = new Prediction[16];
        private readonly MatchPresentation _preset;
        private readonly FpsPresentationBank _bank;
        private readonly AudioClip[] _legacy;
        private int _voice, _casingHead, _casingCount, _predictionHead, _predictionCount;
        private int _seat = -1, _round = -1, _sequence, _lastEvent, _confirmation, _drawTick;
        private int _reloadStart, _reloadBeat, _lastOwnShot, _dryTick, _fireTick, _clockFrame;
        private readonly System.Collections.Generic.Dictionary<WeaponDefinition, (WeaponInstance local, WeaponInstance confirmed)> _cadence = new();
        private int _fireEquipTick, _confirmedShot;
        private string _reloadItem, _fireItem;
        private int _cancelledReload = -1;
        private float _volume = 1f;
        private bool _paused;
        private double _clock;

        public float Volume
        {
            get => _volume;
            set { _volume = value; foreach (var voice in _voices) voice.volume = value; }
        }

        public SeatAudio(AudioSource source, MatchAudioClips bank, MatchPresentation preset, ContentCatalog catalog = null)
        {
            _preset = preset;
            _catalog = catalog;
            if (catalog)
                for (int i = 0; i < catalog.Entries.Count; i++)
                    if (catalog.Entries[i] is WeaponDefinition gun)
                        _cadence[gun] = (new WeaponInstance(gun, null), new WeaponInstance(gun, null));
            _bank = FpsPresentationBank.Load();
            _legacy = new[] { bank.step, bank.shot, bank.utility, bank.echoTail, bank.objective, bank.devicePulse,
                preset && preset.deviceBurstSound ? preset.deviceBurstSound : bank.deviceBurst };
            for (int i = 0; i < _voices.Length; i++)
            {
                var voice = _voices[i] = i == 0 ? source : source.gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;
            }
        }

        internal void CancelReload(in SeatView view)
        {
            if (view.ReloadEnd > view.Match.Tick) _cancelledReload = view.ReloadStart;
        }

        public bool Predict(in SeatView view, WeaponDefinition gun, bool pressed, in ShotInputWindow window)
        {
            if (view.Health <= 0 || view.Match.Paused || view.Match.Phase is RoundPhase.Buy or RoundPhase.Finished ||
                view.Held is HeldSlot.Knife or HeldSlot.Utility or HeldSlot.Objective || view.ReloadEnd > view.Match.Tick ||
                view.InteractionFraction > 0f) return false;
            EnsureListener(view);
            int tick = window.Tick;
            if (_fireItem != gun.Id || _fireEquipTick != view.EquipTick)
            {
                _fireItem = gun.Id;
                _fireEquipTick = view.EquipTick;
                _fireTick = _confirmedShot = -1;
                _predictionCount = 0;
                if (_cadence.TryGetValue(gun, out var pair)) { pair.local.BeginRound(); pair.confirmed.BeginRound(); }
            }
            if (pressed && view.Magazine == 0 && _dryTick != tick)
            {
                _dryTick = tick;
                Cue(FpsCue.DryFire, .48f);
                return false;
            }
            if (view.Magazine <= 0 || _fireTick == tick) return false;
            if (window.Sequence == 0 ? !view.CanStartShot : !OnlineShotReady(view, gun, window)) return false;
            _fireTick = tick;
            if (_predictionCount == _predictions.Length) PopPrediction();
            _predictions[(_predictionHead + _predictionCount++) % _predictions.Length] =
                new Prediction { tick = tick, after = view.LastShotTick, sequence = window.Sequence, item = gun.Id };
            Play(new SoundClue { Kind=SoundKind.Gun, Own=true, WeaponClass=gun.Class, Suppressed=gun.Suppressed, ItemId=gun.Id }, view);
            return true;
        }

        private bool OnlineShotReady(in SeatView view, WeaponDefinition gun, in ShotInputWindow window)
        {
            if (!_cadence.TryGetValue(gun, out var cadence)) return false;
            if (view.LastShotTick > _confirmedShot && view.LastShotTick >= view.EquipTick && view.LastShotTick >= 0)
            {
                _confirmedShot = view.LastShotTick;
                cadence.confirmed.RecordShot(_confirmedShot);
                if (_confirmedShot > _fireTick) cadence.local.RecordShot(_confirmedShot);
            }

            int outstanding = 0;
            for (int i = 0; i < _predictionCount; i++)
            {
                var shot = _predictions[(_predictionHead + i) % _predictions.Length];
                if (shot.sequence == window.Sequence) return false;
                if (shot.sequence > window.AppliedSequence) outstanding++;
            }
            if (outstanding >= view.Magazine) return false;

            int latestShot = Mathf.Max(_confirmedShot, outstanding > 0 ? _fireTick : -1);
            int ready = outstanding > 0 ? cadence.local.NextFireTick : 0;
            if (!view.CanStartShot || _confirmedShot >= window.PermissionTick)
                ready = Mathf.Max(ready, cadence.confirmed.NextFireTick);
            if (window.Tick < ready || window.PermissionTick < view.EquipTick) return false;
            // A false flag belongs to the roster snapshot's next tick. Only a known shot on this draw
            // can explain that flag and allow an edge on the predicted cooldown deadline.
            if (!view.CanStartShot && (latestShot < 0 || latestShot < view.ReloadStart ||
                ready <= window.PermissionTick + 1)) return false;
            cadence.local.RecordShot(window.Tick);
            return true;
        }

        private void PopPrediction() { _predictionHead = (_predictionHead + 1) % _predictions.Length; _predictionCount--; }

        private bool Predicted(in SoundClue clue, bool online)
        {
            while (_predictionCount > 0)
            {
                var prediction = _predictions[_predictionHead];
                if (clue.Tick - prediction.tick > (online ? MatchRules.TickRate : 0)) { PopPrediction(); continue; }
                if (prediction.item != clue.ItemId || clue.Tick <= prediction.after || !online && clue.Tick != prediction.tick)
                    return false;
                PopPrediction();
                return true;
            }
            return false;
        }

        public void Stop()
        {
            foreach (var voice in _voices) voice.Stop();
            _seat = _round = -1;
            _casingCount = _predictionCount = 0;
            _paused = false;
        }

        private void EnsureListener(in SeatView view)
        {
            if (view.Seat == _seat && view.Match.Round == _round) return;
            Stop();
            _seat = view.Seat;
            _round = view.Match.Round;
            _sequence = 0;
            _fireTick = _cancelledReload = -1;
            _lastEvent = _confirmation = _reloadStart = _dryTick = -100000;
            _drawTick = view.EquipTick;
            _lastOwnShot = view.LastShotTick;
            _fireItem = _reloadItem = null;
        }

        public void Present(in SeatView view, ArenaWorld world = null, float alpha = 0f, int appliedInput = 0,
            SeatDatagramClient roster = null)
        {
            EnsureListener(view);
            if (view.Match.Paused != _paused)
            {
                _paused = view.Match.Paused;
                foreach (var voice in _voices) { if (_paused) voice.Pause(); else voice.UnPause(); }
            }
            if (_paused || view.Seat < 0) return;
            if (_clockFrame != Time.frameCount) { _clockFrame = Time.frameCount; _clock += Time.unscaledDeltaTime; }
            while (_casingCount > 0 && _casings[_casingHead].at <= _clock)
            {
                Cue(FpsCue.Casing, .28f, _casings[_casingHead].pan);
                _casingHead = (_casingHead + 1) % _casings.Length;
                _casingCount--;
            }
            if (view.Health > 0) Handling(view, alpha);
            if (_preset && _preset.hitConfirm && view.LastConfirmationTick >= 0 && view.LastConfirmationTick != _confirmation &&
                view.Match.Tick - view.LastConfirmationTick < 6)
            {
                _confirmation = view.LastConfirmationTick;
                Cue(FpsCue.Impact, .40f);
            }
            if (world != null)
            {
                int latest = world.LatestSound(_seat);
                _sequence = Mathf.Clamp(_sequence, latest - 32, latest);
                while (_sequence < latest)
                    if (world.TrySound(_seat, ++_sequence, out var clue) && view.Match.Tick - clue.Tick <= 8)
                        Authority(clue, view, false);
                return;
            }
            if (view.Heard is SoundClue heard && heard.Tick != _lastEvent && view.Match.Tick - heard.Tick <= 8)
            {
                _lastEvent = heard.Tick;
                Authority(heard, view, true, roster);
            }
            // The wire can carry a newer non-gun clue in the same snapshot as our shot.
            if (view.LastShotTick > _lastOwnShot && view.Match.Tick - view.LastShotTick <= 8 && view.WeaponId != null)
            {
                var weapon = _catalog ? _catalog.Find<WeaponDefinition>(view.WeaponId) : null;
                if (weapon)
                    Authority(new SoundClue { Kind = SoundKind.Gun, Own = true, Tick = view.LastShotTick, ItemId = weapon.Id,
                        WeaponClass = weapon.Class, Suppressed = weapon.Suppressed, Melee = view.LastMelee }, view, true);
            }
            // Both the magazine and last-shot tick in this snapshot already include these inputs.
            while (_predictionCount > 0 && _predictions[_predictionHead].sequence <= appliedInput) PopPrediction();
        }

        private readonly ContentCatalog _catalog;
        private void Authority(in SoundClue clue, in SeatView listener, bool online, SeatDatagramClient roster = null)
        {
            if (clue.Own && clue.Kind == SoundKind.Gun)
            {
                if (online && clue.Tick <= _lastOwnShot) return;
                _lastOwnShot = clue.Tick;
                if (Predicted(clue, online)) return;
            }
            Play(clue, listener, roster);
        }

        private void Handling(in SeatView view, float alpha)
        {
            if (view.EquipTick != _drawTick)
            {
                _drawTick = view.EquipTick;
                if (_fireEquipTick != view.EquipTick) _predictionCount = 0;
            }
            float frame = view.Match.Tick + alpha;
            if (_cancelledReload == view.ReloadStart || view.ReloadEnd <= view.ReloadStart || frame >= view.ReloadEnd || frame < view.ReloadStart ||
                view.EquipTick > view.ReloadStart || view.Held is HeldSlot.Knife or HeldSlot.Utility or HeldSlot.Objective)
            {
                _reloadItem = null;
                return;
            }
            if (_reloadStart != view.ReloadStart || _reloadItem != view.WeaponId)
            {
                _reloadStart = view.ReloadStart;
                _reloadItem = view.WeaponId;
                _reloadBeat = 0;
            }
            float t = (frame - _reloadStart) / (view.ReloadEnd - _reloadStart);
            if (_reloadBeat == 0 && t >= .16f) { Cue(FpsCue.MagOut, .48f); _reloadBeat++; }
            if (_reloadBeat == 1 && t >= .56f) { Cue(FpsCue.MagIn, .48f); _reloadBeat++; }
            if (_reloadBeat == 2 && t >= .82f) { Cue(FpsCue.BoltRack, .43f); _reloadBeat++; }
        }

        private HeldItemLibrary Library => _preset ? _preset.heldItems : null;

        private AudioClip ItemCue(SoundClue clue)
        {
            if (!Library) return null;
            if (clue.Kind == SoundKind.DevicePulse) return Library.devicePulse;
            if (clue.Kind == SoundKind.DeviceBurst) return Library.deviceBurst;
            var actions = Library.Find(clue.Kind == SoundKind.Objective ? HeldItemLibrary.ObjectiveId : clue.ItemId);
            if (actions == null) return null;
            if (clue.Kind == SoundKind.Gun && clue.WeaponClass == WeaponClass.Knife)
                return clue.Melee == MeleeAction.Rear ? actions.rearSound :
                    clue.Melee == MeleeAction.Heavy ? actions.heavySound : actions.activateSound;
            return actions.activateSound;
        }

        private const float SelfStep = .09f, FriendlyStep = .07f, EnemyStep = .18f;

        internal static float FootstepGain(bool own, bool friendly, float distance, float range, float audibleRange)
        {
            if (own) return SelfStep;
            if (distance >= audibleRange) return 0f;
            float gain = friendly ? FriendlyStep : EnemyStep;
            if (audibleRange < range)
            {
                // Fade the last metre before the referee's wall-limited hearing cutoff.
                gain *= (friendly ? .45f : .55f) * Mathf.SmoothStep(0f, 1f, audibleRange - distance);
            }
            return gain * Mathf.Pow(1f - distance / range, 1.8f);
        }

        private static float ResolveStepGain(in SoundClue clue, in SeatView listener, SeatDatagramClient roster)
        {
            if (clue.StepGain is float gain) return gain;
            if (clue.Own) return SelfStep;

            // Legacy LocalMatch staggers each seat's 14 m steps across 22 ticks. Echoes share the step kind.
            const float range = 14f;
            for (int seat = 0; seat < LocalMatch.Seats; seat++)
            {
                if (seat == listener.Seat || (clue.Tick + seat * 7) % 22 != 0) continue;
                bool visible = false;
                var source = roster != null ? roster.Member(seat, out visible) : default;
                var ear = listener.Position + Vector3.up * SeatMovement.EyeHeight(listener.Motion.Crouch);
                Vector3 delta;
                bool friendly = false;
                if (visible && source.Health > 0)
                {
                    delta = source.Position + Vector3.up * SeatMovement.EyeHeight(source.Motion.Crouch) - ear;
                    friendly = source.Side == listener.Side;
                }
                else if (listener.VisibleEnemy is Contact enemy && enemy.Seat == seat)
                    delta = enemy.Position - ear;
                else break;

                int bearing = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 360f) / 45f) % 8;
                if (bearing == clue.Bearing) return FootstepGain(false, friendly, delta.magnitude, range, range);
                break;
            }
            return .03f;
        }

        private void Play(in SoundClue clue, in SeatView listener, SeatDatagramClient roster = null)
        {
            float pan = clue.Own ? 0f : Mathf.Sin((clue.Bearing * 45f - listener.Yaw) * Mathf.Deg2Rad) * .7f;
            if (_bank && clue.Kind == SoundKind.Gun && clue.WeaponClass != WeaponClass.Knife)
            {
                var type = FpsPresentationBank.Fire(clue.WeaponClass, clue.Suppressed, clue.ItemId);
                Voice(_bank.Sound(type), .51f, pan, UnityEngine.Random.Range(.97f, 1.03f));
                if (_casingCount < _casings.Length)
                    _casings[(_casingHead + _casingCount++) % _casings.Length] = new Casing { at = _clock + .26, pan = pan };
                return;
            }
            if (clue.Kind == SoundKind.Step)
            {
                var surface = clue.Surface switch
                {
                    FootstepSurface.Metal => FpsCue.Metal,
                    FootstepSurface.Wood => FpsCue.Wood,
                    _ => FpsCue.Concrete
                };
                float gain = ResolveStepGain(clue, listener, roster);
                if (gain > 0f) Voice(_bank ? _bank.Sound(surface) : _legacy[(int)SoundKind.Step], gain, pan);
                return;
            }
            var clip = ItemCue(clue);
            if (!clip) clip = _legacy[(int)clue.Kind];
            if (clip) Voice(clip, clue.Kind == SoundKind.DeviceBurst ? .76f : .51f, pan);
        }

        private void Cue(FpsCue cue, float gain, float pan = 0f)
        {
            if (_bank) Voice(_bank.Sound(cue), gain, pan);
        }

        private void Voice(AudioClip clip, float gain, float pan, float pitch = 1f)
        {
            if (!clip) return;
            var source = _voices[_voice];
            _voice = (_voice + 1) % _voices.Length;
            source.Stop();
            source.pitch = pitch;
            source.panStereo = pan;
            source.PlayOneShot(clip, gain);
        }

        public void Dispose() => Stop();
    }
}
