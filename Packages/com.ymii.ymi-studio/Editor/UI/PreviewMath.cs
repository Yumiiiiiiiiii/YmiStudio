using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum ViewMode { Fit, Fill, Actual, Custom }
    public enum LayoutClass { Small, Compact, Medium, Large }

    /// <summary>プレビューの表示倍率と位置の計算。撮影カメラには一切触れない。
    /// zoom は「書き出し1ピクセルが画面の何ピクセルか」(1 = 100%)。pan は中央からのずれ(ポイント)。</summary>
    public static class PreviewMath
    {
        public static float FitZoom(Vector2 box, Vector2 image, float ppp) =>
            Mathf.Max(0.001f, Mathf.Min(box.x * ppp / image.x, box.y * ppp / image.y));

        public static float FillZoom(Vector2 box, Vector2 image, float ppp) =>
            Mathf.Max(0.001f, Mathf.Max(box.x * ppp / image.x, box.y * ppp / image.y));

        public static float Zoom(ViewMode mode, float custom, Vector2 box, Vector2 image, float ppp)
        {
            switch (mode)
            {
                case ViewMode.Fill: return FillZoom(box, image, ppp);
                case ViewMode.Actual: return 1;
                case ViewMode.Custom: return ClampZoom(custom, box, image, ppp);
                default: return FitZoom(box, image, ppp);
            }
        }

        public static float ClampZoom(float zoom, Vector2 box, Vector2 image, float ppp)
        {
            var fit = FitZoom(box, image, ppp);
            return Mathf.Clamp(zoom, fit * 0.5f, Mathf.Max(4f, fit * 8f));
        }

        /// <summary>画像が表示域より小さい方向は中央固定、大きい方向は端まで。</summary>
        public static Vector2 ClampPan(Vector2 box, Vector2 size, Vector2 pan)
        {
            var x = Mathf.Max(0, (size.x - box.x) * 0.5f);
            var y = Mathf.Max(0, (size.y - box.y) * 0.5f);
            return new Vector2(Mathf.Clamp(pan.x, -x, x), Mathf.Clamp(pan.y, -y, y));
        }

        public static Rect ImageRect(Vector2 box, Vector2 image, float zoom, Vector2 pan, float ppp)
        {
            var size = image * (zoom / ppp);
            return new Rect((box - size) * 0.5f + ClampPan(box, size, pan), size);
        }

        /// <summary>カーソルの下にある画素が動かないように倍率を変えたときの pan。</summary>
        public static Vector2 ZoomAt(Vector2 box, Vector2 cursor, Vector2 pan, float oldZoom, float newZoom)
        {
            var offset = cursor - box * 0.5f;
            return offset - (offset - pan) * (newZoom / oldZoom);
        }

        /// <summary>画像内の範囲(0〜1、左上原点)が表示域いっぱいになる倍率と位置。</summary>
        public static void Focus(Vector2 box, Vector2 image, Rect area, float ppp, out float zoom, out Vector2 pan)
        {
            zoom = ClampZoom(Mathf.Min(box.x * ppp / Mathf.Max(1, area.width * image.x), box.y * ppp / Mathf.Max(1, area.height * image.y)), box, image, ppp);
            var size = image * (zoom / ppp);
            pan = Vector2.Scale(new Vector2(0.5f, 0.5f) - area.center, size);
        }

        /// <summary>境目で行き来しないよう、前の区分から余分に12px動いたときだけ切り替える。</summary>
        public static LayoutClass Classify(float width, LayoutClass previous)
        {
            var raw = Raw(width);
            if (raw == previous) return previous;
            var shifted = Raw(raw > previous ? width - 12 : width + 12);
            return raw > previous ? (shifted > previous ? shifted : previous) : (shifted < previous ? shifted : previous);
        }

        static LayoutClass Raw(float width) =>
            width >= 1400 ? LayoutClass.Large : width >= 1000 ? LayoutClass.Medium : width >= 700 ? LayoutClass.Compact : LayoutClass.Small;
    }
}
