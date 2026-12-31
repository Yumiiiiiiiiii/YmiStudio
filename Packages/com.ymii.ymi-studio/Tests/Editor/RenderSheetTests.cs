using System.IO;
using NUnit.Framework;
using UnityEngine;
using Ymi.PhotoStudio.Mmd;

namespace Ymi.PhotoStudio.Tests
{
    /// <summary>見た目の確認用。環境変数 YMI_SHEET_DIR があるときだけマネキンのMMD再生を画像にする。</summary>
    public class RenderSheetTests
    {
        [Test]
        public void MmdContactSheet()
        {
            var folder = System.Environment.GetEnvironmentVariable("YMI_SHEET_DIR");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("YMI_SHEET_DIR が未指定");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "sample_motion.vmd");
            File.WriteAllBytes(path, VmdWriter.Write(MmdSample.Motion()));
            var go = Mannequin.Create();
            try
            {
                using (var session = new StudioSession())
                {
                    session.SetActor(0, go);
                    var actor = session.State.actors[0];
                    actor.poseId = MmdPlayer.PoseId; actor.clipPath = path; actor.position = Vector3.zero;
                    session.State.camera.free = true;
                    session.State.camera.position = new Vector3(0, 0.9f, 3.2f);
                    session.State.camera.euler = new Vector3(3, 180, 0);
                    session.State.camera.focalLength = 50;
                    const int w = 300, h = 400;
                    var sheet = new Texture2D(w * 4, h * 3, TextureFormat.RGB24, false);
                    for (int i = 0; i < 12; i++)
                    {
                        actor.clipTime = 0.5f * i + (i == 0 ? 0 : 0.0f);
                        if (i == 11) actor.clipTime = 5.5f;
                        session.MarkDirty();
                        var shot = session.Capture(w, h, CaptureMode.Full);
                        sheet.SetPixels(i % 4 * w, (2 - i / 4) * h, w, h, shot.GetPixels());
                        Object.DestroyImmediate(shot);
                    }
                    File.WriteAllBytes(Path.Combine(folder, "mmd_sheet.png"), sheet.EncodeToPNG());
                    Object.DestroyImmediate(sheet);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
