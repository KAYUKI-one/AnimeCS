using System;
using AnimeCS.Content;
using AnimeCS.Match;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AnimeCS.Play
{
    internal sealed class KeyboardSeat : ISeatDriver, IDisposable
    {
        private readonly InputActionMap _map;
        private readonly InputAction _move, _look, _fire, _use, _walk, _jump, _crouch, _scope;
        private bool _switch, _drop, _reload, _clicked, _utility;
        private int _jumpTicks;
        private bool _pausePressed, _shopPressed, _inspect, _confirm, _cancel, _skipLook;
        private int _cycle, _shopStep;
        private bool _active;
        private bool _shopping, _canLook, _blockFire;
        public bool ShopLook => _scope.IsPressed();
        internal bool Orbiting { get; set; }
        public bool Shopping
        {
            get => _shopping;
            set
            {
                if (_shopping == value) return;
                _shopping = value;
                ClearEdges();
                _jumpTicks = 0;
                _skipLook = true;
                _blockFire = _fire.IsPressed();
            }
        }
        private Vector2 _movePulse;
        private readonly System.Collections.Generic.Queue<SeatIntent> _orders = new();
        private bool _zoom;
        private HeldSlot _slot;
        private int _round=-1;
        private float _yaw, _pitch;
        public float Sensitivity { get; set; } = .1f;
        public float ViewYaw => _yaw;
        public float ViewPitch => _pitch;
        internal bool PredictPress => _clicked && CanPredictTrigger;
        internal bool PredictHeld => _fire.IsPressed() && CanPredictTrigger;
        private bool CanPredictTrigger => _active && !_shopping && !_blockFire && !_reload && !_drop && !_switch && !_utility && !_use.IsPressed() && _slot==HeldSlot.Current && _cycle==0;

        internal bool ChangesHeldItem(in SeatView seat) => _active && !Shopping &&
            (_drop || _switch || _cycle != 0 || _slot != HeldSlot.Current && _slot != seat.Held && _slot switch
            {
                HeldSlot.Primary => seat.PrimaryId != null,
                HeldSlot.Sidearm => seat.SidearmId != null,
                HeldSlot.Knife => seat.KnifeId != null,
                HeldSlot.Utility => seat.Utilities.Total > 0,
                HeldSlot.Objective => seat.HasObjective,
                _ => false
            });

        public KeyboardSeat(InputActionAsset actions)
        {
            _map = actions.FindActionMap("Player", true).Clone();
            _move = _map.FindAction("Move", true); _look = _map.FindAction("Look", true);
            _fire = _map.FindAction("Attack", true); _use = _map.FindAction("Interact", true);
            _walk = _map.FindAction("Sprint", true); _jump = _map.FindAction("Jump", true);
            _crouch = _map.FindAction("Crouch", true);
            _move.performed += RememberMove;
            BindSlot("Previous", HeldSlot.Primary);
            BindSlot("Next", HeldSlot.Sidearm);
            BindSlot("Knife", HeldSlot.Knife);
            BindSlot("UtilitySlot", HeldSlot.Utility);
            BindSlot("Objective", HeldSlot.Objective);
            BindSlot("LastWeapon", HeldSlot.Current);
            Action("PauseMatch").performed += _ => _pausePressed = true;
            Action("BuyMenu").performed += _ => _shopPressed = true;
            Action("DropHeld").performed += _ => _drop = true;
            Action("Reload").performed += _ => _reload = true;
            Action("ThrowUtility").performed += _ => _utility = true;
            _scope = Action("Scope");
            _scope.performed += _ => { if (_active && !Shopping) _zoom = true; };
            Action("Inspect").performed += _ => _inspect = true;
            var wheel = Action("CycleWeapon");
            wheel.performed += e => { float value = e.ReadValue<float>(); if (Mathf.Abs(value) > .01f) _cycle = value < 0 ? 1 : -1; };
            Action("ShopPrevious").performed += _ => _shopStep--;
            Action("ShopNext").performed += _ => _shopStep++;
            Action("ShopConfirm").performed += _ => _confirm = true;
            Action("ShopUndo").performed += _ => _cancel = true;
            _map.Enable();
        }

        private InputAction Action(string name)
        {
            var action = _map.FindAction(name);
            if (action != null) return action;
            // Older supplied maps can inherit new actions from the project-wide input asset.
            var fallback = InputSystem.actions.FindActionMap("Player", true).FindAction(name, true);
            action = _map.AddAction(name, fallback.type, interactions: fallback.interactions,
                processors: fallback.processors, expectedControlLayout: fallback.expectedControlType);
            foreach (var binding in fallback.bindings) action.AddBinding(binding);
            return action;
        }

        public void ReadMenuKeys(out bool pause, out bool shop)
        {
            pause = _pausePressed;
            shop = _shopPressed;
            _pausePressed = _shopPressed = false;
        }

        public void ReadShop(out int step, out bool confirm, out bool cancel)
        {
            step = _shopStep; confirm = _confirm; cancel = _cancel;
            _shopStep = 0; _confirm = _cancel = false;
        }

        public void SyncRound(in SeatView view, bool force=false)
        {
            if (!force && _round == view.Match.Round) return;
            if(_round>=0 && _round!=view.Match.Round) ResetPointer();
            _round = view.Match.Round; _yaw = view.Yaw; _pitch = view.Pitch;
        }

        public void ResetPointer()
        {
            _skipLook = true; _orders.Clear(); _blockFire=_fire.IsPressed();
            _jumpTicks = _shopStep = 0;
            _pausePressed = _shopPressed = _confirm = _cancel = false;
            ClearEdges();
        }

        private void BindSlot(string name, HeldSlot selection)
        {
            var action = Action(name);
            // The private map owns these callbacks. Latch in event order until the next match tick.
            action.performed += _ =>
            {
                _slot = selection;
                _switch = selection == HeldSlot.Current;
            };
        }

        private void RememberMove(InputAction.CallbackContext context)
        {
            var value = context.ReadValue<Vector2>();
            if (value.sqrMagnitude > .001f) _movePulse = value;
        }

        private void ClearEdges()
        {
            _zoom = _switch = _drop = _reload = _clicked = _utility = _inspect = false; _cycle = 0;
            _movePulse = Vector2.zero; _slot=HeldSlot.Current;
        }

        public void Sample(bool active, bool lookAllowed=true, float magnification=1f)
        {
            _active = active;
            if (!active)
            {
                _canLook = false;
                _jumpTicks = 0;
                ClearEdges();
                return;
            }
            if (!_fire.IsPressed()) _blockFire=false;
            var look = lookAllowed && _canLook && !_skipLook ? _look.ReadValue<Vector2>() : Vector2.zero;
            _canLook=lookAllowed; _skipLook=false;
            // Pointer deltas already integrate motion. A stick supplies a rate, independent of render FPS.
            if (_look.activeControl?.device is Gamepad or Joystick)
                look *= (1100f + 850f * Mathf.Clamp01(look.sqrMagnitude)) * Mathf.Min(Time.unscaledDeltaTime, .05f);
            ApplyLookDelta(look, magnification);
            _clicked |= _fire.WasPressedThisFrame();
            if (!_shopping && _jump.WasPressedThisFrame())
                _jumpTicks = Mathf.CeilToInt(.08f / SeatMovement.StepTime);
        }

        internal void ApplyLookDelta(Vector2 delta,float magnification)
        {
            delta /= Mathf.Max(1f, magnification);
            _yaw += delta.x * Sensitivity;
            _pitch = Mathf.Clamp(_pitch + delta.y * Sensitivity, -82, 82);
        }

        public void Order(BuySlot slot, string id, bool cancel) =>
            _orders.Enqueue(new SeatIntent { Buy = slot, ItemId = id, CancelPurchase = cancel });

        public SeatIntent Decide(in SeatView view)
        {
            SyncRound(view);
            var input = _orders.Count > 0 ? _orders.Dequeue() : default;
            input.Yaw = _yaw; input.Pitch = _pitch;
            if (!_active || view.Health <= 0 || view.Match.Paused || view.Match.Phase == RoundPhase.Finished)
            {
                _jumpTicks = 0;
                ClearEdges();
                return input;
            }
            if (Shopping)
            {
                // The shop owns all gameplay controls. Right-button look has already updated the angles.
                input.LowerScope = true;
                ClearEdges();
                return input;
            }
            var local = _move.ReadValue<Vector2>();
            var facing = Quaternion.Euler(0, _yaw, 0);
            var world = facing * new Vector3(local.x, 0, local.y);
            input.Move = new Vector2(world.x, world.z);
            var pulse = facing * new Vector3(_movePulse.x, 0, _movePulse.y);
            input.BrakeTap = new Vector2(pulse.x, pulse.z);
            if (_jumpTicks > 0)
            {
                input.Jump = view.Motion.Grounded;
                _jumpTicks = input.Jump ? 0 : _jumpTicks - 1;
            }
            input.Crouch = _crouch.IsPressed();
            input.FirePressed = !_blockFire && _clicked;
            input.Fire = !_blockFire && (_fire.IsPressed() || _clicked); input.Interact = _use.IsPressed(); input.Walk = _walk.IsPressed();
            input.Select=_slot;input.SwitchWeapon = _switch; input.DropHeld = _drop; input.Inspect = _inspect; input.Cycle = Orbiting ? 0 : _cycle; input.Reload = _reload;
            input.Zoom = !Orbiting && _zoom;
            input.LowerScope = Orbiting;
            input.ThrowUtility = _utility;
            ClearEdges();
            return input;
        }
        public void Dispose() { _move.performed -= RememberMove; _map.Disable(); _map.Dispose(); }
    }
}
