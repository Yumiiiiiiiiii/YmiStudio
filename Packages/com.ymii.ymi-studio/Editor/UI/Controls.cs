using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    /// <summary>詳細パネルの部品。値の変更は呼び出し側のコールバックだけで伝える。</summary>
    static class Controls
    {
        public static Label Header(VisualElement parent, string text)
        {
            var l = new Label(text);
            l.AddToClassList("header");
            parent.Add(l);
            return l;
        }

        public static Label Note(VisualElement parent, string text)
        {
            var l = new Label(text);
            l.AddToClassList("note");
            parent.Add(l);
            return l;
        }

        public static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            parent.Add(row);
            return row;
        }

        public static Button Button(VisualElement parent, string text, Action click, string tooltip = null)
        {
            var b = new Button(click) { text = text, tooltip = tooltip ?? "" };
            parent.Add(b);
            return b;
        }

        /// <summary>数値入力付きスライダー。右の↺で項目ごとに戻す。</summary>
        public static Slider Slider(VisualElement parent, string label, float min, float max, float value, float reset,
            Action<float> changed, string tooltip = null)
        {
            var row = Row(parent);
            var slider = new Slider(label, min, max) { showInputField = true, value = value, tooltip = tooltip ?? "" };
            slider.AddToClassList("grow");
            slider.RegisterValueChangedCallback(e => changed(e.newValue));
            row.Add(slider);
            var b = Button(row, "↺", () => slider.value = reset, "この項目を戻す");
            b.AddToClassList("small");
            return slider;
        }

        public static Toggle Toggle(VisualElement parent, string label, bool value, Action<bool> changed, string tooltip = null)
        {
            var t = new Toggle(label) { value = value, tooltip = tooltip ?? "" };
            t.RegisterValueChangedCallback(e => changed(e.newValue));
            parent.Add(t);
            return t;
        }

        public static void Color(VisualElement parent, string label, Color value, Action<Color> changed)
        {
            var f = new ColorField(label) { value = value, showAlpha = false, hdr = false };
            f.RegisterValueChangedCallback(e => changed(e.newValue));
            parent.Add(f);
        }

        public static DropdownField Dropdown(VisualElement parent, string label, IList<string> ids, IList<string> names,
            string value, Action<string> changed)
        {
            var list = names.ToList();
            var index = Mathf.Max(0, ids.IndexOf(value));
            var d = new DropdownField(label, list, index);
            d.RegisterValueChangedCallback(e =>
            {
                var i = d.index;
                if (i >= 0 && i < ids.Count) changed(ids[i]);
            });
            parent.Add(d);
            return d;
        }
    }
}
