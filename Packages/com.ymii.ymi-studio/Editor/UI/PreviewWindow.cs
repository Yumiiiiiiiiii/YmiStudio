using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>プレビューだけの別ウィンドウ。描画はStudioが行い、ここは表示するだけ。</summary>
    public sealed class PreviewWindow : EditorWindow
    {
        StudioWindow studio;
        float zoom = 1;
        Vector2 pan;
        bool fit = true;

        public static PreviewWindow Open(StudioWindow source)
        {
            var w = GetWindow<PreviewWindow>();
            w.titleContent = new GUIContent("Ymi プレビュー");
            w.minSize = new Vector2(240, 240);
            w.studio = source;
            w.Show();
            source.RequestRender();
            return w;
        }

        /// <summary>開いているときの表示域(画面ピクセル)。描画解像度を決めるのに使う。</summary>
        public static Vector2 PixelSize
        {
            get
            {
                var open = Resources.FindObjectsOfTypeAll<PreviewWindow>();
                return open.Length == 0 ? Vector2.zero : open[0].position.size * EditorGUIUtility.pixelsPerPoint;
            }
        }

        public static void RepaintAll()
        {
            foreach (var w in Resources.FindObjectsOfTypeAll<PreviewWindow>()) w.Repaint();
        }

        void OnGUI()
        {
            if (studio == null)
            {
                var open = Resources.FindObjectsOfTypeAll<StudioWindow>();
                studio = open.Length > 0 ? open[0] : null;
            }
            var box = position.size;
            EditorGUI.DrawRect(new Rect(Vector2.zero, box), new Color32(16, 16, 18, 255));
            var texture = studio == null || studio.VideoMode ? null : studio.PreviewTexture;
            if (texture == null)
            {
                GUI.Label(new Rect(12, 12, box.x - 24, 60), "Ymi Studio の写真画面でアバターを選ぶと、ここに表示されます。", EditorStyles.wordWrappedLabel);
                return;
            }
            var ppp = EditorGUIUtility.pixelsPerPoint;
            var image = new Vector2(texture.width, texture.height);
            var fitZoom = PreviewMath.FitZoom(box, image, ppp);
            // 倍率は全体表示に対する比で持つ(描画解像度が変わっても見た目が動かない)
            var current = fitZoom * (fit ? 1 : zoom);
            var e = Event.current;
            if (e.type == EventType.ScrollWheel)
            {
                var next = Mathf.Clamp((fit ? 1 : zoom) * (1 - e.delta.y * 0.05f), 0.5f, 8f);
                pan = PreviewMath.ZoomAt(box, e.mousePosition, pan, current, fitZoom * next);
                zoom = next; fit = false; e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseDrag) { pan += e.delta; e.Use(); Repaint(); }
            else if (e.type == EventType.MouseDown && e.clickCount == 2) { fit = true; pan = Vector2.zero; e.Use(); Repaint(); }
            var rect = PreviewMath.ImageRect(box, image, fitZoom * (fit ? 1 : zoom), pan, ppp);
            pan = PreviewMath.ClampPan(box, rect.size, pan);   // 端を越えて引いた分はためない
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill);
        }

        void OnInspectorUpdate() => Repaint();
    }
}
