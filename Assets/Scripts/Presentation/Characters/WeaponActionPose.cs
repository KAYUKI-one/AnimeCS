using AnimeCS.Content;
using AnimeCS.Match;
using UnityEngine;

namespace AnimeCS.Play
{
    // Animation offsets live in aim space; grip contacts stay in each skin's model space.
    internal struct WeaponActionPose
    {
        internal Vector3 Offset, Angles, InsertOffset, SlideOffset;
        internal Quaternion InsertRotation;
        internal struct Inertia
        {
            private Vector2 _previous, _lag, _velocity;
            private float _bank;
            private bool _ready;

            internal void Apply(ref WeaponActionPose pose, float yaw, float pitch, Vector2 movement, float runSpeed, float aimWeight, float dt)
            {
                var look = new Vector2(yaw, pitch);
                if (!_ready || dt <= 0f) { _ready = true; _previous = look; return; }
                var rate = new Vector2(Mathf.DeltaAngle(_previous.x, yaw), Mathf.DeltaAngle(_previous.y, pitch)) / dt;
                _previous = look;
                var target = new Vector2(Mathf.Clamp(-rate.x * .012f, -1.6f, 1.6f), Mathf.Clamp(rate.y * .012f, -1.6f, 1.6f));
                _lag = Vector2.SmoothDamp(_lag, target, ref _velocity, .072f, Mathf.Infinity, dt);
                float angle = yaw * Mathf.Deg2Rad;
                float lateral = (movement.x * Mathf.Cos(angle) - movement.y * Mathf.Sin(angle)) / Mathf.Max(.1f, runSpeed);
                _bank = Mathf.Lerp(_bank, -.72f * Mathf.Clamp(lateral, -1f, 1f), 1f - Mathf.Exp(-13f * dt));
                pose.Angles += new Vector3(_lag.y, _lag.x, _bank) * aimWeight;
                pose.Offset += Vector3.ClampMagnitude(new Vector3(_lag.x, -_lag.y, 0f) * .00625f, .01f) * aimWeight;
            }
        }
        internal float Release, Handle, Dip, Hinge;
        internal const float DrawSeconds = .35f;
        internal const float SwapPoint = .31f;

        internal static float DrawProgress(in SeatView seat, float alpha) =>
            Mathf.Clamp01((seat.Match.Tick + alpha - seat.EquipTick) * SeatMovement.StepTime / DrawSeconds);

        private static float Ease(float from, float to, float time) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, time));

        internal static float InspectSeconds(InspectStyle style) =>
            style is InspectStyle.StraightBlade or InspectStyle.RingBlade or InspectStyle.FoldingBlade?2.15f:2.65f;

        private static void Inspect(ref WeaponActionPose pose,InspectStyle style,float seconds)
        {
            bool blade=style is InspectStyle.StraightBlade or InspectStyle.RingBlade or InspectStyle.FoldingBlade;
            float t=seconds/InspectSeconds(style);
            if(t<0 || t>=1)return;
            float show=Ease(0,.24f,t)*(1-Ease(.78f,1,t));
            float second=Ease(.40f,.62f,t);
            Vector3 first,reverse;
            switch(style)
            {
                case InspectStyle.StraightBlade: first=new(-17,27,-48);reverse=new(-6,-18,30);break;
                case InspectStyle.RingBlade: first=new(-21,39,-94);reverse=new(-3,-24,53);break;
                case InspectStyle.FoldingBlade:
                    float flick=Ease(.14f,.26f,t)*(1-Ease(.28f,.44f,t));
                    pose.Hinge=114f*flick;
                    first=new(19,31,-62);reverse=new(-15,-27,41);break;
                case InspectStyle.Sidearm: first=new(-19,-36,-33);reverse=new(-8,-20,14);break;
                case InspectStyle.Precision: first=new(-7,-32,-22);reverse=new(-3,-24,-8);break;
                default: first=new(-12,-46,-29);reverse=new(-5,-35,3);break;
            }
            pose.Offset=new Vector3(blade?-.038f:-.075f,blade?.046f:.058f,.033f)*show;
            pose.Angles=Vector3.Lerp(first,reverse,second)*show;
        }

        private static void Apply(ref WeaponActionPose pose, HandlingTrack track, float elapsed)
        {
            if (track == null || !track.Sample(elapsed, out var sample)) return;
            pose.Offset += sample.offset;
            pose.Angles += sample.angles;
            pose.Hinge += sample.hinge;
        }

        internal static WeaponActionPose Sample(in SeatView seat, WeaponDefinition weapon, float alpha, bool view, float scale, HeldItemActions actions = null,
            FpsPresentationBank bank = null, float clock = 0f)
        {
            var pose = new WeaponActionPose { InsertRotation = Quaternion.identity };
            bool authored = view && bank && weapon && weapon.Class != WeaponClass.Knife;
            float steadiness = seat.ScopeLevel > 0 ? .07f : 1f;
            float frame = seat.Match.Tick + alpha;
            if (weapon && seat.ReloadEnd > seat.ReloadStart && frame < seat.ReloadEnd)
            {
                float t = Mathf.InverseLerp(seat.ReloadStart, seat.ReloadEnd, frame);
                bool compact=weapon.Class==WeaponClass.Pistol;
                float tilt = Ease(0,.18f,t) * (1 - Ease(.78f,1,t));
                pose.Release = Ease(.04f,.21f,t) * (1 - Ease(.78f,.96f,t));
                pose.Handle = Ease(.34f,.53f,t) * (1 - Ease(.59f,.74f,t));
                float travel = Ease(.20f,.43f,t) * (1 - Ease(.57f,.75f,t));
                float seatTap=Ease(.70f,.75f,t)*(1-Ease(.75f,.83f,t));
                pose.InsertOffset = new Vector3(-.048f,compact?-.132f:-.177f,-.037f)*travel + Vector3.up*.011f*seatTap;
                pose.Offset = new Vector3(.018f,.031f,.035f)*tilt+Vector3.up*.013f*seatTap;
                pose.Angles = new Vector3(-10,-14,compact?-32:-25)*tilt+new Vector3(-3,0,4)*seatTap;
                if (authored)
                {
                    // The source's magazine seats at 49%. Align that contact with the game's 56% foley beat.
                    float clipTime = t < .56f ? t * (.49f / .56f) : Mathf.Lerp(.49f, 1f, (t - .56f) / .44f);
                    var sample = bank.Sample(WeaponMotion.Reload, clipTime);
                    pose.Offset = sample.body * .76f;
                    pose.Angles = sample.angles * .72f;
                    pose.InsertOffset = Vector3.ClampMagnitude(sample.magazine * (compact ? .20f : .27f), compact ? .14f : .19f);
                    pose.InsertRotation = sample.magazineRotation;
                    pose.SlideOffset = sample.slide;
                    pose.Release = Ease(.03f, .17f, t) * (1f - Ease(.59f, .79f, t));
                }
            }
            else
            {
                float inspectAge = (frame - seat.InspectTick) * SeatMovement.StepTime;
                if (actions?.inspect != null) Apply(ref pose, actions.inspect, inspectAge);
                else if (weapon) Inspect(ref pose, weapon.Inspect, inspectAge);
                float age=(frame-seat.LastShotTick)*SeatMovement.StepTime;
                if (weapon && weapon.Class == WeaponClass.Knife && seat.LastShotTick >= seat.EquipTick)
                    Apply(ref pose, actions?.Attack(seat.LastMelee), age);
                if (authored)
                {
                    float speed = seat.Motion.Velocity.magnitude / Mathf.Max(.1f, weapon.RunSpeed);
                    float step = Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Run), 1f);
                    var idle = bank.Sample(WeaponMotion.Idle, Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Idle), 1f));
                    var run = bank.Sample(WeaponMotion.Run, step);
                    var sprint = bank.Sample(WeaponMotion.Sprint, Mathf.Repeat(clock / bank.Seconds(WeaponMotion.Sprint), 1f));
                    if (seat.Motion.Grounded)
                    {
                        run.body *= .33f;
                        run.angles *= .33f;
                        sprint.body *= .33f;
                        sprint.angles *= .33f;
                    }
                    var gait = FpsPresentationBank.WeaponSample.Blend(idle, run, Mathf.InverseLerp(0f, .51f, speed));
                    gait = FpsPresentationBank.WeaponSample.Blend(gait, sprint, Mathf.InverseLerp(.51f, 1f, speed));
                    pose.Offset += gait.body * (.53f * steadiness);
                    pose.Angles += gait.angles * (.42f * steadiness);
                    if (seat.LastShotTick >= 0 && seat.LastShotTick >= seat.EquipTick && age >= 0f && age < bank.Seconds(WeaponMotion.Shoot))
                    {
                        var shot = bank.Sample(WeaponMotion.Shoot, age / bank.Seconds(WeaponMotion.Shoot));
                        pose.Offset += shot.body;
                        pose.Angles += shot.angles;
                        pose.SlideOffset = shot.slide;
                    }
                }
                else if(weapon && weapon.Class!=WeaponClass.Knife && seat.LastShotTick>=seat.EquipTick && age>=0 && age<.24f)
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
            if (authored) pose.Offset.x += .018f * Mathf.Sin(Mathf.PI * draw) * pose.Dip;
            if (!view) { pose.Angles *= .56f; pose.Offset *= .65f; }
            pose.Angles *= scale; pose.Offset *= scale; pose.InsertOffset *= scale; pose.Release *= scale; pose.Handle *= scale;
            return pose;
        }
    }
}
