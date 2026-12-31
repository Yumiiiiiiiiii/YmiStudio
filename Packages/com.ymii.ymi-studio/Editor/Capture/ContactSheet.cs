using System;
using System.IO;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>複数の設定を一覧画像にする。プリセットの確認とサンプル作成に使う。</summary>
    public static class ContactSheet
    {
        public static void Save(StudioSession session, string path, int count, int columns, int cellWidth, int cellHeight, Action<int> configure)
        {
            var rows = Mathf.CeilToInt(count / (float)columns);
            var sheet = new Texture2D(columns * cellWidth, rows * cellHeight, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var blank = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < blank.Length; i++) blank[i] = new Color32(20, 20, 20, 255);
            sheet.SetPixels32(blank);
            var original = session.State.Clone();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    configure(i);
                    session.MarkDirty();
                    var cell = session.Capture(cellWidth, cellHeight);
                    sheet.SetPixels32(i % columns * cellWidth, (rows - 1 - i / columns) * cellHeight, cellWidth, cellHeight, cell.GetPixels32());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                sheet.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllBytes(path, path.EndsWith(".jpg") ? sheet.EncodeToJPG(92) : sheet.EncodeToPNG());
            }
            finally
            {
                session.State = original;
                session.MarkDirty();
                UnityEngine.Object.DestroyImmediate(sheet);
            }
        }
    }
}
