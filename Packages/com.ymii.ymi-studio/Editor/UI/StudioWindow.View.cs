using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    // プレビューの見え方(倍率・位置・背景色・別ウィンドウ)。撮影の構図と解像度は変えない。
    public sealed partial class StudioWindow
    {
        [SerializeField] ViewMode viewMode;
        [SerializeField] float viewZoom = 1;
        [SerializeField] Vector2 viewPan;
        [SerializeField] int viewBackground;

        static readonly string[] ViewNames = { "全体を表示", "領域を埋める", "100%", "自由倍率" };
        static readonly Color[] Backgrounds =
        {
            new Color32(16, 16, 18, 255), new Color32(96, 96, 100, 255), new Color32(232, 232, 234, 255), Color.black,
        };

        DropdownField viewField;
        readonly List<VisualElement> wideView = new List<VisualElement>();
        Label zoomLabel;

        Vector2 BoxSize => previewHost == null ? Vector2.zero : previewHost.contentRect.size - new Vector2(8, 8);
        Vector2 ImagePixels => new Vector2(export.width, export.height);
        public float ViewZoom => PreviewMath.Zoom(viewMode, viewZoom, BoxSize, ImagePixels, EditorGUIUtility.pixelsPerPoint);

        void Layout()
        {
            if (previewHost == null) return;
            var box = previewHost.contentRect;
            if (float.IsNaN(box.width) || box.width < 10 || box.height < 10) return;
            var ppp = EditorGUIUtility.pixelsPerPoint;
            var zoom = ViewZoom;
            var rect = PreviewMath.ImageRect(BoxSize, ImagePixels, zoom, viewPan, ppp);
            rect.position += new Vector2(4, 4);
            foreach (var e in new VisualElement[] { previewImage, overlay })
            {
                e.style.left = rect.x; e.style.top = rect.y;
                e.style.width = rect.width; e.style.height = rect.height;
                e.style.right = StyleKeyword.Auto; e.style.bottom = StyleKeyword.Auto;
            }
            if (zoomLabel != null) zoomLabel.text = Mathf.RoundToInt(zoom * 100) + "%";
            viewField?.SetValueWithoutNotify(ViewNames[(int)viewMode]);
        }

        void SetView(ViewMode mode, float zoom, Vector2 pan)
        {
            viewMode = mode; viewZoom = zoom; viewPan = pan;
            Layout();
            // 描き直しは少し待つ。表示だけの変更なので状態は汚さない
            draftPending = true;
        }

        public void ResetView() => SetView(ViewMode.Fit, 1, Vector2.zero);

        void ZoomView(float factor, Vector2 cursor)
        {
            var old = ViewZoom;
            var next = PreviewMath.ClampZoom(old * factor, BoxSize, ImagePixels, EditorGUIUtility.pixelsPerPoint);
            SetView(ViewMode.Custom, next, PreviewMath.ZoomAt(BoxSize, cursor - new Vector2(4, 4), viewPan, old, next));
        }

        void PanView(Vector2 delta)
        {
            var size = ImagePixels * (ViewZoom / EditorGUIUtility.pixelsPerPoint);
            viewPan = PreviewMath.ClampPan(BoxSize, size, viewPan + delta);
            Layout();
        }

        /// <summary>顔またはアバター全体を拡大表示する。撮影カメラは動かさない。</summary>
        void FocusView(bool face)
        {
            var rig = Rig;
            var cam = session?.Camera;
            if (rig == null || cam == null) return;
            var head = rig.Bone(HumanBodyBones.Head).position;
            var u = rig.HeadUnit;
            var points = new List<Vector3>();
            if (face)
                foreach (var x in new[] { -1f, 1f })
                    foreach (var y in new[] { -0.4f, 1.3f }) points.Add(head + new Vector3(x * u * 0.7f, y * u, 0));
            else
            {
                points.Add(head + Vector3.up * u * 1.3f);
                foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                    if (b != HumanBodyBones.LastBone && rig.Bone(b) != null) points.Add(rig.Bone(b).position);
            }
            Vector2 min = Vector2.one, max = Vector2.zero;
            foreach (var p in points)
            {
                var v = cam.WorldToViewportPoint(p);
                var q = new Vector2(v.x, 1 - v.y);
                min = Vector2.Min(min, q); max = Vector2.Max(max, q);
            }
            var area = Rect.MinMaxRect(Mathf.Clamp01(min.x), Mathf.Clamp01(min.y), Mathf.Clamp01(max.x), Mathf.Clamp01(max.y));
            if (area.width <= 0 || area.height <= 0) return;
            if (!face) area = Rect.MinMaxRect(Mathf.Clamp01(area.xMin - 0.04f), Mathf.Clamp01(area.yMin - 0.02f), Mathf.Clamp01(area.xMax + 0.04f), Mathf.Clamp01(area.yMax + 0.04f));
            PreviewMath.Focus(BoxSize, ImagePixels, area, EditorGUIUtility.pixelsPerPoint, out var zoom, out var pan);
            SetView(ViewMode.Custom, zoom, pan);
        }

        void ApplyViewBackground()
        {
            var area = previewHost?.parent;
            if (area != null) area.style.backgroundColor = Backgrounds[Mathf.Clamp(viewBackground, 0, Backgrounds.Length - 1)];
        }

        VisualElement BuildViewBar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("preview-bar");
            wideView.Clear();
            viewField = new DropdownField(ViewNames.ToList(), (int)viewMode) { tooltip = "プレビューの表示方法。撮影される画像は変わりません。" };
            viewField.AddToClassList("view-field");
            viewField.RegisterValueChangedCallback(_ =>
            {
                var mode = (ViewMode)viewField.index;
                SetView(mode, mode == ViewMode.Custom ? ViewZoom : 1, Vector2.zero);
            });
            bar.Add(viewField);
            zoomLabel = new Label("100%");
            zoomLabel.AddToClassList("zoom-label");
            bar.Add(zoomLabel);
            Controls.Button(bar, "顔", () => FocusView(true), "顔を拡大して表示(撮影の構図は変わりません)");
            Controls.Button(bar, "体", () => FocusView(false), "アバター全体を拡大して表示(撮影の構図は変わりません)");
            Controls.Button(bar, "表示リセット", ResetView, "倍率と位置を戻す(ダブルクリックでも可)");
            Controls.Button(bar, "構図に戻す", () => { Edit("camera-reset", () => Framing.ApplyPreset(State.camera, State.camera.framing)); RebuildDetail(); }, "撮影カメラを選択中の構図へ戻す");
            Controls.Button(bar, "ガイド▾", GuideMenu, "構図ガイド・ハンドル・効果なし比較");
            wideView.Add(Controls.Button(bar, "背景色", NextBackground, "プレビューの余白の色を切り替える(写真には入りません)"));
            Controls.Button(bar, "最大化", ToggleMaximize, "左右と下のパネルを隠す/戻す (Esc)");
            wideView.Add(Controls.Button(bar, "全画面", ToggleFullscreen, "ウィンドウを最大化してプレビューだけを表示 (Esc)"));
            wideView.Add(Controls.Button(bar, "別窓", () => PreviewWindow.Open(this), "プレビューを別のウィンドウで表示"));
            return bar;
        }

        void NextBackground()
        {
            viewBackground = (viewBackground + 1) % Backgrounds.Length;
            ApplyViewBackground();
        }

        void GuideMenu()
        {
            var menu = new GenericMenu();
            void Item(string name, bool on, Action<bool> set) => menu.AddItem(new GUIContent(name), on, () => { set(!on); overlay.MarkDirtyRepaint(); });
            Item("三分割", gThirds, v => gThirds = v);
            Item("中央", gCenter, v => gCenter = v);
            Item("黄金比", gGolden, v => gGolden = v);
            Item("対角", gDiagonal, v => gDiagonal = v);
            Item("安全枠", gSafe, v => gSafe = v);
            Item("丸アイコン", gCircle, v => gCircle = v);
            menu.AddSeparator("");
            Item("ポーズのハンドル", handles, v => handles = v);
            Item("効果なし比較", compare, v => { compare = v; RequestRender(); });
            menu.ShowAsContext();
        }

        void ToggleFullscreen()
        {
            if (maximizedPreview && maximized) { maximized = false; ToggleMaximize(); return; }
            if (!maximizedPreview) ToggleMaximize();
            maximized = true;
        }
    }
}
