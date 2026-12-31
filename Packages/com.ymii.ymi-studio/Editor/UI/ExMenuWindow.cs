using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Ymi.PhotoStudio
{
    /// <summary>VRChat風のExpressions Menu。円形・一覧・パラメータ確認の3表示。</summary>
    public sealed class ExMenuWindow : EditorWindow
    {
        [SerializeField] int actor, view;
        [SerializeField] List<string> path = new List<string>();   // 開いているサブメニュー名
        [SerializeField] string search = "";

        StudioWindow studio;
        VisualElement body;
        int seen = -1, hover = -1;
        ExControl puppet;
        ExControl pressed;
        readonly Vector2 center = new Vector2(180, 180);

        [MenuItem("Tools/Ymi Studio/EXメニュー")]
        public static ExMenuWindow Open()
        {
            var w = GetWindow<ExMenuWindow>("EXメニュー");
            w.minSize = new Vector2(380, 480);
            return w;
        }

        StudioWindow Studio => studio != null ? studio : studio = StudioWindow.Open();

        void OnEnable() => EditorApplication.update += Poll;
        void OnDisable() => EditorApplication.update -= Poll;

        void Poll()
        {
            if (body == null || studio == null || studio.ExVersion == seen || pressed != null) return;
            if (view == 2 || puppet == null) Rebuild();
        }

        void CreateGUI()
        {
            studio = StudioWindow.Open();
            var bar = new Toolbar();
            rootVisualElement.Add(bar);
            void Add(string text, Action click) => bar.Add(new ToolbarButton(click) { text = text });
            Add("Avatar A", () => { actor = 0; path.Clear(); puppet = null; Rebuild(); });
            Add("Avatar B", () => { actor = 1; path.Clear(); puppet = null; Rebuild(); });
            Add("円形", () => { view = 0; Rebuild(); });
            Add("一覧", () => { view = 1; Rebuild(); });
            Add("パラメータ", () => { view = 2; Rebuild(); });
            body = new ScrollView();
            body.style.flexGrow = 1;
            rootVisualElement.Add(body);
            Rebuild();
        }

        void Note(string text)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = 6; label.style.marginRight = 6; label.style.marginTop = 4;
            body.Add(label);
        }

        public void Rebuild()
        {
            if (body == null) return;
            seen = Studio.ExVersion;
            body.Clear();
            actor = Mathf.Clamp(actor, 0, Mathf.Max(0, Studio.ActorCount - 1));
            Note($"操作対象: Avatar {(char)('A' + actor)} ({Studio.ActorName(actor)})");
            var runtime = Studio.RuntimeOf(actor);
            if (runtime == null)
            {
                Note(Av3Runtime.Unavailable() ?? "このアバターは未接続です。");
                var connect = new Button(() => { var error = Studio.ConnectEx(actor); Rebuild(); if (error != null) Note(error); }) { text = "このアバターのEXメニューに接続" };
                connect.SetEnabled(Av3Runtime.Unavailable() == null);
                body.Add(connect);
                return;
            }
            if (actor < Studio.Shot.actors.Count)
            {
                var mode = new EnumField("反映の範囲", Studio.Shot.actors[actor].runtimeMode);
                mode.tooltip = "Hybrid: 衣装やギミックはAnimator、体のポーズと選んだ表情は撮影ツール。VRChat: 体と表情もAnimator優先。Photo: 表示とMaterialだけ写す。";
                mode.RegisterValueChangedCallback(e => Studio.Edit("ex-mode", () => Studio.Shot.actors[actor].runtimeMode = (RuntimeMode)e.newValue));
                body.Add(mode);
            }
            if (!runtime.Ready) Note("エミュレーターの準備中です…");
            if (runtime.Menu == null) Note("このアバターにはExpressions Menuがありません。");
            if (view == 0) Radial(runtime);
            else if (view == 1) ListView(runtime);
            else Debugger(runtime);
        }

        Object CurrentMenu(Av3Runtime runtime, out List<string> valid)
        {
            var menu = runtime.Menu;
            valid = new List<string>();
            foreach (var name in path)
            {
                var next = ExMenu.Controls(menu).FirstOrDefault(c => c.type == ExType.SubMenu && c.name == name && c.subMenu != null);
                if (next == null) break;
                menu = next.subMenu;
                valid.Add(name);
            }
            return menu;
        }

        static bool IsOn(Av3Runtime r, ExControl c) => c.parameter.Length > 0 && r.Has(c.parameter) && Mathf.Abs(r.Get(c.parameter) - c.value) < 0.01f;

        static string Plain(string text) => System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]+>", "");

        static string StateText(Av3Runtime r, ExControl c)
        {
            if (c.type == ExType.Toggle) return IsOn(r, c) ? "ON" : "OFF";
            if (c.type == ExType.RadialPuppet && c.subParameters.Count > 0) return Mathf.RoundToInt(r.Get(c.subParameters[0]) * 100) + "%";
            if (c.type == ExType.SubMenu) return "▶";
            if (c.type == ExType.TwoAxisPuppet || c.type == ExType.FourAxisPuppet) return "✥";
            return "";
        }

        // ---------------- 操作 ----------------

        void Remember(ExControl c)
        {
            if (actor >= Studio.Shot.actors.Count) return;
            var list = Studio.Shot.actors[actor].exRecent;
            var name = Plain(c.name);
            list.Remove(name);
            list.Insert(0, name);
            if (list.Count > 8) list.RemoveRange(8, list.Count - 8);
        }

        public void Press(ExControl c)
        {
            var runtime = Studio.RuntimeOf(actor);
            if (runtime == null) return;
            if (c.type != ExType.SubMenu) Remember(c);
            switch (c.type)
            {
                case ExType.Button:
                    pressed = c;
                    Studio.SetExParameter(actor, c.parameter, c.value, c.name);
                    break;
                case ExType.Toggle:
                    Studio.SetExParameter(actor, c.parameter, IsOn(runtime, c) ? 0 : c.value, c.name);
                    break;
                case ExType.SubMenu:
                    if (c.parameter.Length > 0) Studio.SetExParameter(actor, c.parameter, c.value, c.name);
                    path.Add(c.name);
                    break;
                default:
                    puppet = c;
                    if (c.parameter.Length > 0) Studio.SetExParameter(actor, c.parameter, c.value, c.name);
                    break;
            }
        }

        public void Release()
        {
            if (pressed == null) return;
            Studio.ReleaseExParameter(actor, pressed.parameter, 0);
            pressed = null;
        }

        public void Back()
        {
            var runtime = Studio.RuntimeOf(actor);
            if (puppet != null)
            {
                if (puppet.parameter.Length > 0) Studio.SetExParameter(actor, puppet.parameter, 0, puppet.name);
                puppet = null;
                return;
            }
            if (path.Count == 0 || runtime == null) return;
            var menu = CurrentMenuParent(runtime);
            var opened = ExMenu.Controls(menu).FirstOrDefault(c => c.name == path[path.Count - 1]);
            if (opened != null && opened.parameter.Length > 0) Studio.SetExParameter(actor, opened.parameter, 0, opened.name);
            path.RemoveAt(path.Count - 1);
        }

        Object CurrentMenuParent(Av3Runtime runtime)
        {
            var last = path[path.Count - 1];
            path.RemoveAt(path.Count - 1);
            var menu = CurrentMenu(runtime, out _);
            path.Add(last);
            return menu;
        }

        /// <summary>Puppetへの入力。offset は中心からの位置(右と上が正、長さ1が円周)。</summary>
        public void Drive(ExControl c, Vector2 offset, bool dragging = false)
        {
            if (offset.magnitude > 1) offset.Normalize();
            var s = c.subParameters;
            if (c.type == ExType.RadialPuppet && s.Count > 0)
            {
                if (offset.sqrMagnitude < 0.01f) return;
                var turn = Mathf.Repeat(Mathf.Atan2(offset.x, offset.y) / (Mathf.PI * 2), 1);
                var now = Studio.RuntimeOf(actor)?.Get(s[0]) ?? 0;
                if (dragging && now > 0.75f && turn < 0.25f) turn = 1;      // ドラッグ中に100%から0%へ一周して飛ばないようにする
                else if (dragging && now < 0.25f && turn > 0.75f) turn = 0;
                Studio.SetExParameter(actor, s[0], turn, c.name);
            }
            else if (c.type == ExType.TwoAxisPuppet && s.Count > 1)
            {
                Studio.SetExParameter(actor, s[0], offset.x, c.name);
                Studio.SetExParameter(actor, s[1], offset.y, c.name);
            }
            else if (c.type == ExType.FourAxisPuppet && s.Count > 3)
            {
                Studio.SetExParameter(actor, s[0], Mathf.Max(0, offset.y), c.name);
                Studio.SetExParameter(actor, s[1], Mathf.Max(0, offset.x), c.name);
                Studio.SetExParameter(actor, s[2], Mathf.Max(0, -offset.y), c.name);
                Studio.SetExParameter(actor, s[3], Mathf.Max(0, -offset.x), c.name);
            }
        }

        // ---------------- 円形 ----------------

        void Radial(Av3Runtime runtime)
        {
            var controls = ExMenu.Controls(CurrentMenu(runtime, out var valid));
            path = valid;
            Note(puppet != null ? Plain(puppet.name) + ": 円の中をドラッグ。中央の「戻る」で閉じます。" : "ホーム" + string.Concat(path.Select(p => " › " + Plain(p))));

            var dial = new VisualElement();
            dial.style.width = 360; dial.style.height = 360;
            dial.style.alignSelf = Align.Center;
            body.Add(dial);
            var readout = new Label();

            void Place(VisualElement e, Vector2 at, float width, float height)
            {
                e.style.position = Position.Absolute;
                e.style.left = at.x - width / 2; e.style.top = at.y - height / 2;
                e.style.width = width; e.style.height = height;
                e.pickingMode = PickingMode.Ignore;
                dial.Add(e);
            }
            var count = controls.Count;
            Vector2 Direction(int i) => new Vector2(Mathf.Sin(i * Mathf.PI * 2 / count), -Mathf.Cos(i * Mathf.PI * 2 / count));

            if (puppet == null)
                for (int i = 0; i < count; i++)
                {
                    var c = controls[i];
                    var cell = new VisualElement();
                    cell.style.alignItems = Align.Center; cell.style.justifyContent = Justify.Center;
                    if (c.icon != null) { var image = new Image { image = c.icon }; image.style.width = 34; image.style.height = 34; cell.Add(image); }
                    var name = new Label(Plain(c.name));
                    name.style.whiteSpace = WhiteSpace.Normal; name.style.unityTextAlign = TextAnchor.MiddleCenter; name.style.fontSize = 11;
                    cell.Add(name);
                    var state = new Label(StateText(runtime, c));
                    state.style.fontSize = 11; state.style.color = IsOn(runtime, c) ? new Color(0.5f, 1, 0.6f) : new Color(0.75f, 0.75f, 0.8f);
                    cell.Add(state);
                    Place(cell, center + Direction(i) * 118, 92, 86);
                }
            var middle = new Label(puppet != null || path.Count > 0 ? "戻る" : "EX");
            middle.style.unityTextAlign = TextAnchor.MiddleCenter;
            Place(middle, center, 80, 30);
            if (puppet != null) Place(readout, center + new Vector2(0, 40), 200, 40);
            readout.style.unityTextAlign = TextAnchor.MiddleCenter;

            void Read()
            {
                if (puppet == null) return;
                var r = Studio.RuntimeOf(actor);
                if (r != null) readout.text = string.Join("  ", puppet.subParameters.Where(x => x.Length > 0).Select(x => r.Get(x).ToString("0.00")));
            }
            Read();

            dial.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                p.fillColor = new Color(0.12f, 0.2f, 0.24f, 0.95f);
                p.BeginPath(); p.Arc(center, 172, 0, 360); p.Fill();
                if (puppet == null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        var angle = i * 360f / count - 90;
                        if (i == hover || IsOn(runtime, controls[i]))
                        {
                            p.fillColor = i == hover ? new Color(0.25f, 0.6f, 0.65f, 0.8f) : new Color(0.2f, 0.45f, 0.3f, 0.8f);
                            p.BeginPath();
                            p.Arc(center, 170, angle - 180f / count, angle + 180f / count);
                            p.Arc(center, 52, angle + 180f / count, angle - 180f / count, ArcDirection.CounterClockwise);
                            p.ClosePath(); p.Fill();
                        }
                        var edge = (angle + 180f / count) * Mathf.Deg2Rad;
                        var dir = new Vector2(Mathf.Cos(edge), Mathf.Sin(edge));
                        p.strokeColor = new Color(1, 1, 1, 0.15f); p.lineWidth = 1;
                        p.BeginPath(); p.MoveTo(center + dir * 52); p.LineTo(center + dir * 172); p.Stroke();
                    }
                }
                else if (puppet.type == ExType.RadialPuppet && puppet.subParameters.Count > 0)
                {
                    var value = Studio.RuntimeOf(actor)?.Get(puppet.subParameters[0]) ?? 0;
                    p.strokeColor = new Color(0.4f, 0.9f, 0.9f); p.lineWidth = 16;
                    p.BeginPath(); p.Arc(center, 130, -90, -90 + 360 * Mathf.Clamp01(value)); p.Stroke();
                }
                else
                {
                    p.strokeColor = new Color(1, 1, 1, 0.3f); p.lineWidth = 1;
                    p.BeginPath(); p.MoveTo(center + Vector2.left * 150); p.LineTo(center + Vector2.right * 150); p.Stroke();
                    p.BeginPath(); p.MoveTo(center + Vector2.up * 150); p.LineTo(center + Vector2.down * 150); p.Stroke();
                }
                p.fillColor = new Color(0.08f, 0.1f, 0.13f);
                p.BeginPath(); p.Arc(center, 50, 0, 360); p.Fill();
            };

            int Sector(Vector2 local)
            {
                var d = local - center;
                if (count == 0 || d.magnitude < 52 || d.magnitude > 174) return -1;
                return Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(d.x, -d.y) / (Mathf.PI * 2), 1) * count) % count;
            }
            var dragging = false;
            void Input(Vector2 local, bool moving)
            {
                var d = local - center;
                Drive(puppet, new Vector2(d.x, -d.y) / 140f, moving);
                Read();
                dial.MarkDirtyRepaint();
            }
            dial.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (puppet != null) { if (dragging) Input(e.localPosition, true); return; }
                var next = Sector(e.localPosition);
                if (next != hover) { hover = next; dial.MarkDirtyRepaint(); }
            });
            dial.RegisterCallback<PointerLeaveEvent>(e => { hover = -1; dial.MarkDirtyRepaint(); });
            dial.RegisterCallback<PointerDownEvent>(e =>
            {
                var d = (Vector2)e.localPosition - center;
                if (d.magnitude < 52) { Back(); Rebuild(); return; }
                if (puppet != null) { dragging = true; dial.CapturePointer(e.pointerId); Input(e.localPosition, false); return; }
                var i = Sector(e.localPosition);
                if (i < 0) return;
                var c = controls[i];
                if (c.type == ExType.Button) dial.CapturePointer(e.pointerId);
                Press(c);
                if (c.type != ExType.Button) Rebuild();
            });
            dial.RegisterCallback<PointerUpEvent>(e =>
            {
                dragging = false;
                if (dial.HasPointerCapture(e.pointerId)) dial.ReleasePointer(e.pointerId);
                if (pressed != null) { Release(); Rebuild(); }
            });
        }

        // ---------------- 一覧 ----------------

        void ListView(Av3Runtime runtime)
        {
            var field = new ToolbarSearchField { value = search };
            field.style.width = StyleKeyword.Auto;
            field.RegisterValueChangedCallback(e => { search = e.newValue; Rebuild(); rootVisualElement.Q<ToolbarSearchField>()?.Focus(); });
            body.Add(field);
            var reset = new Button(() =>
            {
                foreach (var p in runtime.Parameters) Studio.SetExParameter(actor, p.name, p.defaultValue, "初期値に戻す");
                Rebuild();
            }) { text = "すべて初期値に戻す" };
            body.Add(reset);
            var favorites = actor < Studio.Shot.actors.Count ? Studio.Shot.actors[actor].exFavorites : new List<string>();
            var visited = new HashSet<Object>();
            var rows = new List<(string key, ExControl control)>();
            void Walk(Object menu, string prefix)
            {
                if (menu == null || !visited.Add(menu)) return;
                foreach (var c in ExMenu.Controls(menu))
                {
                    var key = prefix + Plain(c.name);
                    if (c.type == ExType.SubMenu) Walk(c.subMenu, key + " / ");
                    else rows.Add((key, c));
                }
            }
            Walk(runtime.Menu, "");
            var recent = actor < Studio.Shot.actors.Count ? Studio.Shot.actors[actor].exRecent : new List<string>();
            int Rank(string name) => recent.IndexOf(name) is var at && at >= 0 ? at : int.MaxValue;
            foreach (var (key, c) in rows.OrderByDescending(r => favorites.Contains(r.key)).ThenBy(r => Rank(Plain(r.control.name))))
            {
                if (search.Length > 0 && key.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                var favorite = favorites.Contains(key);
                line.Add(new Button(() =>
                {
                    Studio.Edit("ex-favorite", () => { var list = Studio.Shot.actors[actor].exFavorites; if (!list.Remove(key)) list.Add(key); });
                    Rebuild();
                }) { text = favorite ? "★" : "☆" });
                var changed = new[] { c.parameter }.Concat(c.subParameters).Any(n => runtime.Parameters.Any(p => p.name == n && Mathf.Abs(runtime.Get(n) - p.defaultValue) > 0.001f));
                var label = new Label((changed ? "● " : "") + key + (recent.Contains(Plain(c.name)) ? "  〔最近〕" : ""));
                label.style.width = 190; label.style.whiteSpace = WhiteSpace.Normal;
                line.Add(label);
                var control = c;
                if (c.type == ExType.Toggle)
                {
                    var toggle = new Toggle { value = IsOn(runtime, c) };
                    toggle.RegisterValueChangedCallback(e => { Press(control); Rebuild(); });
                    line.Add(toggle);
                }
                else if (c.type == ExType.Button)
                {
                    var button = new Button { text = "実行" };
                    button.clicked += () => { Press(control); Release(); };
                    line.Add(button);
                }
                else
                {
                    var box = new VisualElement();
                    box.style.flexGrow = 1;
                    for (int i = 0; i < c.subParameters.Count; i++)
                    {
                        var name = c.subParameters[i];
                        if (name.Length == 0 || !runtime.Has(name)) continue;
                        var slider = new Slider(c.type == ExType.TwoAxisPuppet ? -1 : 0, 1) { value = runtime.Get(name), showInputField = true };
                        slider.RegisterValueChangedCallback(e => Studio.SetExParameter(actor, name, e.newValue, control.name));
                        box.Add(slider);
                    }
                    line.Add(box);
                }
                body.Add(line);
            }
            if (rows.Count == 0) Note("操作できる項目がありません。");
        }

        // ---------------- パラメータ ----------------

        void Debugger(Av3Runtime runtime)
        {
            void Row(params string[] cells)
            {
                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                for (int i = 0; i < cells.Length; i++)
                {
                    var label = new Label(cells[i]);
                    label.style.width = i == 0 ? 130 : 50;
                    label.style.overflow = Overflow.Hidden;
                    label.tooltip = cells[i];
                    line.Add(label);
                }
                body.Add(line);
            }
            Row("名前", "型", "初期値", "現在", "保存", "同期");
            foreach (var p in runtime.Parameters)
                Row(p.name, p.type, p.defaultValue.ToString("0.##"), runtime.Has(p.name) ? runtime.Get(p.name).ToString("0.##") : "-", p.saved ? "○" : "", p.synced ? "○" : "");
            Note("変更履歴");
            foreach (var line in Studio.ExHistory.Take(30)) Note(line);
        }
    }
}
