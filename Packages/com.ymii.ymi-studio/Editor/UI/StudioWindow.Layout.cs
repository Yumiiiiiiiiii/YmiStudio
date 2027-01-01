using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    // ウィンドウの大きさに合わせた配置。狭いときはパネルを重ねて表示し、プレビューを優先する。
    public sealed partial class StudioWindow
    {
        [SerializeField] float inspectorWidth = 320;
        [SerializeField] float stripHeight = 180;
        [SerializeField] bool showInspector = true;
        [SerializeField] bool showStrip = true;
        [SerializeField] bool layoutLoaded;
        [NonSerialized] bool drawerOpen;
        [NonSerialized] bool stripOpen;
        LayoutClass layoutClass = LayoutClass.Large;

        const string LayoutKey = "YmiStudio.Layout", SavedKey = "YmiStudio.Layout.Saved";

        [Serializable]
        class LayoutData
        {
            public float inspector = 320, strip = 180;
            public bool showInspector = true, showStrip = true;
            public int background;
        }

        VisualElement bodyRoot, center, stripRoot, vSplit, hSplit;
        ScrollView tabsRoot;
        readonly List<VisualElement> secondary = new List<VisualElement>();

        public LayoutClass CurrentLayout => layoutClass;
        bool Overlay => layoutClass <= LayoutClass.Compact;

        void BuildBody(VisualElement root)
        {
            bodyRoot = new VisualElement();
            bodyRoot.AddToClassList("body");
            root.Add(bodyRoot);

            tabsRoot = new ScrollView(ScrollViewMode.Vertical);
            tabsRoot.AddToClassList("tabs");
            tabsRoot.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            tabsRoot.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            foreach (var (id, name) in Tabs)
            {
                var key = id;
                var b = new Button(() => OnTabClicked(key)) { text = name, name = "tab-" + id };
                b.AddToClassList("tab");
                tabsRoot.Add(b);
            }
            bodyRoot.Add(tabsRoot);

            center = new VisualElement();
            center.AddToClassList("center");
            center.Add(BuildPreview());
            hSplit = Splitter(false, d => { stripHeight = Mathf.Clamp(stripHeight - d, 90, Mathf.Max(90, position.height * 0.6f)); ApplyLayout(); });
            center.Add(hSplit);
            stripRoot = BuildStrip();
            stripRoot.style.flexGrow = 0;
            stripRoot.style.flexShrink = 0;
            center.Add(stripRoot);
            bodyRoot.Add(center);

            vSplit = Splitter(true, d => { inspectorWidth = Mathf.Clamp(inspectorWidth - d, 220, Mathf.Max(220, position.width * 0.6f)); ApplyLayout(); });
            bodyRoot.Add(vSplit);

            detailRoot = new VisualElement();
            detailRoot.AddToClassList("detail");
            detail = new ScrollView();
            detail.AddToClassList("grow");
            detailRoot.Add(detail);
            bodyRoot.Add(detailRoot);

            layoutClass = PreviewMath.Classify(position.width, LayoutClass.Large);
            root.UnregisterCallback<GeometryChangedEvent>(OnRootResized);
            root.RegisterCallback<GeometryChangedEvent>(OnRootResized);
            root.UnregisterCallback<KeyDownEvent>(OnEscape);
            root.RegisterCallback<KeyDownEvent>(OnEscape);
            ApplyLayout();
        }

        VisualElement Splitter(bool vertical, Action<float> drag)
        {
            var s = new VisualElement();
            s.AddToClassList(vertical ? "split-v" : "split-h");
            var last = 0f;
            s.RegisterCallback<PointerDownEvent>(e => { last = vertical ? e.position.x : e.position.y; s.CapturePointer(e.pointerId); e.StopPropagation(); });
            s.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!s.HasPointerCapture(e.pointerId)) return;
                var now = vertical ? e.position.x : e.position.y;
                drag(now - last);
                last = now;
            });
            s.RegisterCallback<PointerUpEvent>(e => { s.ReleasePointer(e.pointerId); SaveLayout(LayoutKey); });
            s.RegisterCallback<PointerCancelEvent>(e => s.ReleasePointer(e.pointerId));
            return s;
        }

        void OnRootResized(GeometryChangedEvent e)
        {
            if (videoMode || bodyRoot == null) return;
            var next = PreviewMath.Classify(e.newRect.width, layoutClass);
            if (next != layoutClass) { layoutClass = next; drawerOpen = stripOpen = false; }
            ApplyLayout();
        }

        void OnEscape(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Escape) return;
            if (maximizedPreview) { maximized = false; ToggleMaximize(); }
            else if (drawerOpen || stripOpen) { drawerOpen = stripOpen = false; ApplyLayout(); }
        }

        void OnTabClicked(string id)
        {
            if (Overlay) { drawerOpen = !(drawerOpen && tab == id); }
            else showInspector = true;
            SelectTab(id);
            ApplyLayout();
        }

        static void Show(VisualElement e, bool on) { if (e != null) e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }

        /// <summary>要素を作り直さず、表示と大きさだけを切り替える。入力中の値やスクロール位置は残る。</summary>
        void ApplyLayout()
        {
            if (bodyRoot == null) return;
            var root = rootVisualElement;
            var width = float.IsNaN(root.layout.width) || root.layout.width < 1 ? position.width : root.layout.width;
            var height = float.IsNaN(root.layout.height) || root.layout.height < 1 ? position.height : root.layout.height;
            foreach (LayoutClass c in Enum.GetValues(typeof(LayoutClass)))
                root.EnableInClassList("layout-" + c.ToString().ToLowerInvariant(), c == layoutClass);

            // 狭い画面ではタブを下の一列にする
            var bottomTabs = layoutClass == LayoutClass.Small;
            if (bottomTabs && tabsRoot.parent != root) { root.Add(tabsRoot); tabsRoot.mode = ScrollViewMode.Horizontal; }
            else if (!bottomTabs && tabsRoot.parent != bodyRoot) { bodyRoot.Insert(0, tabsRoot); tabsRoot.mode = ScrollViewMode.Vertical; }
            Show(tabsRoot, !maximizedPreview);

            var inspector = !maximizedPreview && (Overlay ? drawerOpen : showInspector);
            Show(detailRoot, inspector);
            Show(vSplit, inspector && !Overlay);
            detailRoot.EnableInClassList("drawer", Overlay);
            var w = layoutClass == LayoutClass.Small ? width : Overlay ? Mathf.Min(inspectorWidth, width * 0.7f)
                : Mathf.Min(inspectorWidth, width * (layoutClass == LayoutClass.Large ? 0.4f : 0.3f));
            detailRoot.style.width = Mathf.Max(200, w);

            // 一覧は狭い・低い画面では必要なときだけ。高さは画面の3割まで
            var shortWindow = height < 660;
            var strip = !maximizedPreview && (layoutClass == LayoutClass.Small || shortWindow ? stripOpen : showStrip);
            Show(stripRoot, strip);
            Show(hSplit, strip);
            var limit = layoutClass <= LayoutClass.Compact ? 0.24f : 0.32f;
            stripRoot.style.height = Mathf.Clamp(Mathf.Min(stripHeight, height * limit), 90, 600);

            Show(status, !maximizedPreview && layoutClass >= LayoutClass.Medium && height >= 820);
            foreach (var e in secondary) Show(e, width >= 1300);
            foreach (var e in wideView) Show(e, layoutClass >= LayoutClass.Medium);
            Layout();
        }

        void ToggleInspector()
        {
            if (maximizedPreview) ToggleMaximize();
            if (Overlay) { drawerOpen = !drawerOpen; if (drawerOpen) stripOpen = false; }
            else showInspector = !showInspector;
            ApplyLayout();
            SaveLayout(LayoutKey);
        }

        void ToggleStrip()
        {
            if (maximizedPreview) ToggleMaximize();
            var height = rootVisualElement.layout.height;
            if (layoutClass == LayoutClass.Small || height < 660) { stripOpen = !stripOpen; if (stripOpen) drawerOpen = false; }
            else showStrip = !showStrip;
            ApplyLayout();
            SaveLayout(LayoutKey);
        }

        void ToggleMaximize()
        {
            maximizedPreview = !maximizedPreview;
            ApplyLayout();
        }

        static readonly string[] Workspaces = { "写真撮影", "ポーズ編集", "表情編集", "ライティング調整", "PhysBone調整", "動画制作", "MMD編集", "プレビュー専用", "コンパクト" };

        public void ApplyWorkspace(string name)
        {
            if (name == "動画制作") { SetVideoMode(true); return; }
            maximizedPreview = name == "プレビュー専用";
            showInspector = name != "コンパクト";
            showStrip = name != "PhysBone調整" && name != "コンパクト";
            drawerOpen = stripOpen = false;
            handles = name == "ポーズ編集";
            stripHeight = name == "ポーズ編集" || name == "表情編集" ? 230 : name == "ライティング調整" ? 140 : 180;
            var id = name == "ポーズ編集" ? "pose" : name == "表情編集" ? "expression" : name == "ライティング調整" ? "lighting"
                : name == "PhysBone調整" ? "physbone" : name == "MMD編集" ? "mmd" : "studio";
            if (!maximizedPreview) SelectTab(id);
            ApplyLayout();
            overlay?.MarkDirtyRepaint();
            SaveLayout(LayoutKey);
        }

        void MoreMenu()
        {
            var menu = new GenericMenu();
            void Item(string path, Action action) => menu.AddItem(new GUIContent(path), false, () => action());
            Item("撮影セットを保存", SaveProjectDialog);
            Item("撮影セットを読み込む", LoadProjectDialog);
            Item("編集ビュー", () => PhotoSceneView.Open());
            Item("EXメニュー", () => ExMenuWindow.Open());
            Item("設定を初期状態に戻す", ResetAll);
            menu.AddSeparator("");
            Item("表示/全画面", ToggleFullscreen);
            Item("表示/別ウィンドウ", () => PreviewWindow.Open(this));
            Item("表示/背景色を切り替え", NextBackground);
            menu.AddSeparator("");
            foreach (var w in Workspaces) { var name = w; Item("ワークスペース/" + name, () => ApplyWorkspace(name)); }
            Item("レイアウト/保存", () => SaveLayout(SavedKey));
            Item("レイアウト/保存した配置に戻す", () => { LoadLayout(SavedKey); ApplyLayout(); });
            Item("レイアウト/初期化", () =>
            {
                ApplyData(new LayoutData());
                maximizedPreview = false;
                ResetView();
                ApplyViewBackground();
                ApplyLayout();
                SaveLayout(LayoutKey);
            });
            menu.ShowAsContext();
        }

        void SaveLayout(string key) => EditorPrefs.SetString(key, JsonUtility.ToJson(new LayoutData
        {
            inspector = inspectorWidth, strip = stripHeight, showInspector = showInspector, showStrip = showStrip, background = viewBackground,
        }));

        void LoadLayout(string key)
        {
            var json = EditorPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(json)) return;
            var data = new LayoutData();
            JsonUtility.FromJsonOverwrite(json, data);
            ApplyData(data);
            ApplyViewBackground();
        }

        void ApplyData(LayoutData d)
        {
            inspectorWidth = Mathf.Clamp(d.inspector, 220, 900);
            stripHeight = Mathf.Clamp(d.strip, 90, 600);
            showInspector = d.showInspector;
            showStrip = d.showStrip;
            viewBackground = d.background;
        }
    }
}
