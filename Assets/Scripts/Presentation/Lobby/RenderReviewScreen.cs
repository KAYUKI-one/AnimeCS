using System;
using System.Collections.Generic;
using System.Linq;
using AnimeCS.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace AnimeCS.Play
{
    internal sealed class RenderReviewScreen : IDisposable
    {
        private readonly VisualElement _view, _viewport;
        private readonly RenderReviewStage _stage;
        private readonly DesktopGraphics _graphics;
        private readonly Label _name, _resolution;
        private readonly List<Button> _cards = new();
        private RenderTexture _lastTexture;
        private int _sampling = 2;

        internal RenderReviewScreen(
            VisualElement parent,
            ContentCatalog catalog,
            MatchPresentation style,
            Action close,
            DesktopGraphics graphics = null)
        {
            _graphics = graphics;
            _stage = new RenderReviewStage(style);
            _view = new VisualElement { name = "render-review-screen" };
            _view.AddToClassList("render-review");
            if (style.lobbyTheme) _view.styleSheets.Add(style.lobbyTheme);
            var header = Add(_view, "review-header");
            Button(header, "‹  返回大厅", "review-back", close);
            Label(header, "渲染查看", "review-title");
            _resolution = Label(header, "", "review-resolution");
            _resolution.name = "review-resolution";

            var work = Add(_view, "review-work");
            _viewport = Add(work, "review-viewport");
            _viewport.name = "review-viewport";
            _name = Label(_viewport, "", "review-character");
            _name.name = "review-character";
            Label(_viewport, "拖动环绕  ·  滚轮缩放", "review-hint");
            BindOrbit();
            _viewport.RegisterCallback<GeometryChangedEvent>(_ => Resize());

            var controls = new ScrollView(ScrollViewMode.Vertical);
            controls.AddToClassList("review-controls");
            work.Add(controls);
            var motion = Group(controls, "动作");
            Choices(motion, "review-motion", new[] { "站立", "跑动", "下蹲", "漫步", "展示" }, i => _stage.Action = (RenderReviewStage.Motion)i);
            var actions = Add(motion, "review-row");
            Button(actions, "转身", "review-turn", _stage.Turn);
            var pause = Button(actions, "暂停动画", "review-pause");
            pause.clicked += () =>
            {
                _stage.Paused = !_stage.Paused;
                pause.text = _stage.Paused ? "继续动画" : "暂停动画";
            };

            var lights = Group(controls, "灯光");
            Choices(lights, "review-light", new[] { "棚拍", "日光", "逆光" }, i => _stage.SetLighting((RenderReviewStage.Lighting)i));

            var tuning = new Foldout { text = "实时调参", value = false, name = "review-tuning" };
            tuning.AddToClassList("review-foldout");
            controls.Add(tuning);
            Slider(tuning, "主光水平偏移", "yaw", -180f, 180f, 0f, _stage.SetKeyYawOffset);
            Slider(tuning, "主光俯仰偏移", "pitch", -32f, 47f, 0f, _stage.SetKeyPitchOffset);
            Slider(tuning, "描边倍率", "outline", 0f, 2f, _stage.OutlineScale, _stage.SetOutline);
            Slider(tuning, "边缘光倍率", "rim", 0f, 2f, 1f, _stage.SetRim);
            Slider(tuning, "Bloom 强度", "bloom", 0f, 1.2f, _stage.BloomIntensity, _stage.SetBloom);
            Slider(tuning, "Bloom 阈值", "bloom-threshold", 0.35f, 1.40f, _stage.BloomThreshold, _stage.SetBloomThreshold);
            Slider(tuning, "曝光 EV", "exposure", -2f, 2f, _stage.Exposure, _stage.SetExposure);

            var camera = Add(Group(controls, "镜头"), "review-row");
            Button(camera, "全身", "review-full", () => _stage.Frame(false));
            Button(camera, "特写", "review-closeup", () => _stage.Frame(true));

            BuildGraphicsControls(controls);

            var roster = new ScrollView(ScrollViewMode.Horizontal) { name = "review-roster" };
            roster.AddToClassList("review-roster");
            roster.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _view.Add(roster);
            var outfits = catalog.SeatOutfits.Where(o => o && !o.Archived && o.Character && !o.Character.Archived && o.Character.Model)
                .GroupBy(o => o.Character).Select(group => group.First()).ToArray();
            int initial = Array.FindIndex(outfits, outfit => outfit.Character.Id == "character.lilymain");
            if (initial < 0) initial = Array.FindIndex(outfits, outfit => outfit.Character.Id == "character.lily");
            for (int i = 0; i < outfits.Length; i++)
            {
                int index = i;
                var character = outfits[i].Character;
                var card = Button(roster, "", "review-" + character.Id, () => Select(outfits[index], index));
                card.AddToClassList("review-card");
                card.Add(new Image { image = character.Icon ? character.Icon : character.Portrait, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore });
                Label(card, character.DisplayName, "review-card-name");
                _cards.Add(card);
            }
            if (outfits.Length != 0) Select(outfits[Mathf.Max(0, initial)], Mathf.Max(0, initial));
            parent.Add(_view);
        }

        private void BuildGraphicsControls(VisualElement controls)
        {
            var graphics = new Foldout { text = "画质与精度", value = false, name = "review-graphics" };
            graphics.AddToClassList("review-foldout");
            controls.Add(graphics);

            // Viewport supersampling (2x / 1x)
            Label(graphics, "视口超采样", "review-group-title");
            Choices(graphics, "review-samples", new[] { "2× 采样", "1× 采样" }, i =>
            {
                _sampling = 2 - i;
                Resize();
            });

            // Post-process antialiasing on the Render Review camera
            var postAa = new DropdownField("后处理抗锯齿", new List<string> { "SMAA 高", "FXAA", "关闭" }, _stage.AntialiasingIndex)
            {
                name = "review-post-aa"
            };
            postAa.AddToClassList("review-field");
            postAa.RegisterValueChangedCallback(_ =>
            {
                _stage.SetAntialiasing(postAa.index);
                UpdateResolutionHeader();
            });
            graphics.Add(postAa);

            // Ported Settings Menu pipeline quality controls (Render Scale, MSAA, Main Shadow Resolution)
            if (_graphics != null && _graphics.Supported)
            {
                Label(graphics, "画质预设", "review-group-title");
                var presets = Add(graphics, "review-row");

                var current = _graphics.Current;
                var scaleCaption = Label(graphics, $"渲染精度  {current.Scale}%", "review-group-title");
                var scale = new SliderInt(75, 200) { name = "review-render-scale", value = current.Scale };
                scale.AddToClassList("review-field");
                graphics.Add(scale);

                var samples = new List<int>();
                var aaNames = new List<string>();
                for (int n = 1; n <= _graphics.MaxSamples; n *= 2)
                {
                    samples.Add(n);
                    aaNames.Add(n == 1 ? "关闭" : n + "× MSAA");
                }
                var shadows = new List<int>();
                var shadowNames = new List<string>();
                for (int n = 1024; n <= _graphics.MaxShadow; n *= 2)
                {
                    shadows.Add(n);
                    shadowNames.Add(n + " × " + n);
                }

                var msaa = new DropdownField("管线 MSAA", aaNames, Mathf.Max(0, samples.IndexOf(current.Samples)))
                {
                    name = "review-msaa"
                };
                var shadowRes = new DropdownField("主光阴影", shadowNames, Mathf.Max(0, shadows.IndexOf(current.Shadow)))
                {
                    name = "review-shadow-res"
                };
                msaa.AddToClassList("review-field");
                shadowRes.AddToClassList("review-field");
                graphics.Add(msaa);
                graphics.Add(shadowRes);

                var readout = Label(graphics, "", "review-graphics-readout");
                readout.name = "review-graphics-readout";

                string FormatDimensions(int pct) =>
                    $"{pct}%  ·  {Mathf.FloorToInt(Screen.width * pct * 0.01f)} × {Mathf.FloorToInt(Screen.height * pct * 0.01f)}";

                void RefreshReadout(bool applied = false)
                {
                    scaleCaption.text = $"渲染精度  {scale.value}%";
                    readout.text = applied ? FormatDimensions(scale.value) + "  已应用" : FormatDimensions(scale.value);
                }

                void ApplyPreset(int pct, int multi, int tex)
                {
                    scale.value = pct;
                    msaa.index = Mathf.Max(0, samples.IndexOf(Mathf.Min(multi, _graphics.MaxSamples)));
                    shadowRes.index = Mathf.Max(0, shadows.IndexOf(Mathf.Min(tex, _graphics.MaxShadow)));
                    _graphics.Apply(new PictureQuality(scale.value, samples[msaa.index], shadows[shadowRes.index]), save: true);
                    RefreshReadout(applied: true);
                    UpdateResolutionHeader();
                }

                Button(presets, "默认", "review-quality-default", () => ApplyPreset(_graphics.Default.Scale, _graphics.Default.Samples, _graphics.Default.Shadow));
                Button(presets, "高精度", "review-quality-high", () => ApplyPreset(125, 4, 4096));
                Button(presets, "超采样", "review-quality-ultra", () => ApplyPreset(150, 8, 8192));

                scale.RegisterValueChangedCallback(_ => RefreshReadout());
                var applyBtn = Button(graphics, "应用画质", "review-apply-graphics", () =>
                {
                    _graphics.Apply(new PictureQuality(scale.value, samples[msaa.index], shadows[shadowRes.index]), save: true);
                    RefreshReadout(applied: true);
                    UpdateResolutionHeader();
                });
                applyBtn.AddToClassList("review-apply");
                RefreshReadout();
            }

            // DanbaidongRP Ray-Traced Shadows toggle (safely guarded by SystemInfo.supportsRayTracing)
            var rayTracing = new Toggle("光线追踪阴影")
            {
                name = "review-raytracing",
                value = _stage.RayTracingShadows
            };
            rayTracing.AddToClassList("review-toggle");
            if (_stage.RayTracingSupported)
            {
                rayTracing.RegisterValueChangedCallback(e =>
                {
                    _stage.SetRayTracingShadows(e.newValue);
                    UpdateResolutionHeader();
                });
            }
            else
            {
                rayTracing.SetEnabled(false);
                rayTracing.value = false;
            }
            graphics.Add(rayTracing);
            if (!_stage.RayTracingSupported)
            {
                Label(graphics, "当前图形接口不支持 DXR（需 DX12 光追显卡）", "review-graphics-note");
            }
        }

        private void Select(OutfitDefinition outfit, int index)
        {
            _stage.Select(outfit);
            _name.text = outfit.Character.DisplayName;
            for (int i = 0; i < _cards.Count; i++) _cards[i].EnableInClassList("selected", i == index);
        }

        private void BindOrbit()
        {
            _viewport.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0) _viewport.CapturePointer(evt.pointerId);
            });
            _viewport.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_viewport.HasPointerCapture(evt.pointerId)) _stage.Orbit(evt.deltaPosition);
            });
            _viewport.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (_viewport.HasPointerCapture(evt.pointerId)) _viewport.ReleasePointer(evt.pointerId);
            });
            _viewport.RegisterCallback<WheelEvent>(evt =>
            {
                if (Mathf.Approximately(evt.delta.y, 0f)) return;
                _stage.Zoom(-Mathf.Sign(evt.delta.y));
                evt.StopPropagation();
            });
        }

        private void Resize()
        {
            var size = _viewport.contentRect.size;
            var canvas = _view.layout.size;
            if (!(size.x > 0f && size.y > 0f && canvas.x > 0f && canvas.y > 0f)) return;
            var pixels = new Vector2Int(Mathf.RoundToInt(size.x * Screen.width / canvas.x), Mathf.RoundToInt(size.y * Screen.height / canvas.y));
            _lastTexture = _stage.Resize(pixels, _sampling);
            _viewport.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_lastTexture));
            UpdateResolutionHeader();
        }

        private void UpdateResolutionHeader()
        {
            if (!_lastTexture) return;
            string rt = _stage.RayTracingShadows ? "  ·  DXR光追" : "";
            if (_graphics != null && _graphics.Supported)
            {
                var q = _graphics.Current;
                _resolution.text = $"{_lastTexture.width} × {_lastTexture.height}  ·  {q.Scale}%  ·  {_stage.AntialiasingLabel}  ·  {q.Shadow}阴影{rt}";
            }
            else
            {
                _resolution.text = $"{_lastTexture.width} × {_lastTexture.height}  ·  {_stage.AntialiasingLabel}{rt}";
            }
        }

        private static VisualElement Add(VisualElement host, string style)
        {
            var element = new VisualElement();
            element.AddToClassList(style);
            host.Add(element);
            return element;
        }

        private static Label Label(VisualElement host, string text, string style)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(style);
            host.Add(label);
            return label;
        }

        private static Button Button(VisualElement host, string text, string name, Action action = null)
        {
            var button = new Button(action) { text = text, name = name };
            button.AddToClassList("review-button");
            host.Add(button);
            return button;
        }

        private static VisualElement Group(VisualElement host, string title)
        {
            var group = Add(host, "review-group");
            Label(group, title, "review-group-title");
            return group;
        }

        private static void Slider(VisualElement host, string label, string name, float min, float max, float initial, Action<float> apply)
        {
            var caption = Label(host, $"{label}  {initial:0.00}", "review-group-title");
            var slider = new Slider(min, max) { name = "review-" + name, value = initial };
            slider.RegisterValueChangedCallback(e =>
            {
                caption.text = $"{label}  {e.newValue:0.00}";
                apply(e.newValue);
            });
            host.Add(slider);
        }

        private static void Choices(VisualElement parent, string name, string[] labels, Action<int> select)
        {
            var row = Add(parent, "review-row");
            var buttons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                buttons[i] = Button(row, labels[i], $"{name}-{i}", () =>
                {
                    select(index);
                    for (int j = 0; j < buttons.Length; j++) buttons[j].EnableInClassList("selected", j == index);
                });
            }
            buttons[0].AddToClassList("selected");
        }

        internal void Animate() => _stage.Animate();
        internal void Present() => _stage.Present();

        public void Dispose()
        {
            _view.RemoveFromHierarchy();
            _stage.Dispose();
        }
    }
}
