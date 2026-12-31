using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum ExType { Button, Toggle, SubMenu, TwoAxisPuppet, FourAxisPuppet, RadialPuppet, Unknown }

    public sealed class ExControl
    {
        public string name, parameter;
        public ExType type;
        public float value = 1;
        public Texture2D icon;
        public Object subMenu;
        public readonly List<string> subParameters = new List<string>();
        public readonly List<string> labels = new List<string>();
    }

    public sealed class ExParam
    {
        public string name, type;
        public float defaultValue;
        public bool saved, synced;
    }

    /// <summary>VRCExpressionsMenu / Parameters を SerializedObject で読む(SDKが無くてもコンパイルできる)。</summary>
    public static class ExMenu
    {
        public static List<ExControl> Controls(Object menu)
        {
            var list = new List<ExControl>();
            if (menu == null) return list;
            var controls = new SerializedObject(menu).FindProperty("controls");
            if (controls == null) return list;
            for (int i = 0; i < controls.arraySize; i++)
            {
                var c = controls.GetArrayElementAtIndex(i);
                var type = c.FindPropertyRelative("type");
                var typeName = type.enumValueIndex >= 0 ? type.enumNames[type.enumValueIndex] : "";
                var control = new ExControl
                {
                    name = c.FindPropertyRelative("name").stringValue,
                    parameter = c.FindPropertyRelative("parameter.name")?.stringValue ?? "",
                    value = c.FindPropertyRelative("value").floatValue,
                    icon = c.FindPropertyRelative("icon").objectReferenceValue as Texture2D,
                    subMenu = c.FindPropertyRelative("subMenu").objectReferenceValue,
                    type = System.Enum.TryParse(typeName, out ExType t) ? t : ExType.Unknown,
                };
                var subs = c.FindPropertyRelative("subParameters");
                for (int k = 0; subs != null && k < subs.arraySize; k++) control.subParameters.Add(subs.GetArrayElementAtIndex(k).FindPropertyRelative("name").stringValue);
                var labels = c.FindPropertyRelative("labels");
                for (int k = 0; labels != null && k < labels.arraySize; k++) control.labels.Add(labels.GetArrayElementAtIndex(k).FindPropertyRelative("name").stringValue);
                list.Add(control);
            }
            return list;
        }

        public static List<ExParam> Parameters(Object asset)
        {
            var list = new List<ExParam>();
            if (asset == null) return list;
            var parameters = new SerializedObject(asset).FindProperty("parameters");
            for (int i = 0; parameters != null && i < parameters.arraySize; i++)
            {
                var p = parameters.GetArrayElementAtIndex(i);
                var name = p.FindPropertyRelative("name").stringValue;
                if (string.IsNullOrEmpty(name)) continue;
                var type = p.FindPropertyRelative("valueType");
                list.Add(new ExParam
                {
                    name = name,
                    type = type.enumValueIndex >= 0 ? type.enumNames[type.enumValueIndex] : "?",
                    defaultValue = p.FindPropertyRelative("defaultValue")?.floatValue ?? 0,
                    saved = p.FindPropertyRelative("saved")?.boolValue ?? false,
                    synced = p.FindPropertyRelative("networkSynced")?.boolValue ?? false,
                });
            }
            return list;
        }
    }
}
