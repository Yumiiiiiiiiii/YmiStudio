using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>自動操作(MCP)用の入口。画面と同じ状態・Undoを使う。</summary>
    public sealed partial class StudioWindow
    {
        /// <summary>開いているスタジオ。無ければ開く(バッチモードでは画面を出さずに作る)。</summary>
        public static StudioWindow Instance(bool create = true)
        {
            var existing = Resources.FindObjectsOfTypeAll<StudioWindow>().FirstOrDefault(w => w.session != null);
            if (existing != null || !create) return existing;
            return Application.isBatchMode ? CreateInstance<StudioWindow>() : Open();
        }

        public List<GameObject> ApiAvatars => avatars;
        public ExportSettings ApiExport => export;
        public void ApiEnsureRig() => EnsureRig();

        /// <summary>2人ポーズ。2人そろっていなければ false。</summary>
        public bool ApiApplyDuo(string id)
        {
            EnsureRig();
            var def = PoseLibrary.Duos.FirstOrDefault(d => d.id == id);
            if (def == null || session.Rigs.Count < 2) return false;
            Edit("mcp-duo-" + id, () => DuoApply.Apply(State, def, false, false, ActorHeights(State), ActorLegs(State)));
            return true;
        }

        public VideoView ApiVideo()
        {
            if (video == null) video = new VideoView(this);
            return video;
        }

        public Texture2D ApiCapture(int width, int height, CaptureMode mode)
        {
            SyncSources();
            session.MarkDirty();
            var texture = session.Capture(width, height, mode);
            RequestRender();
            return texture;
        }

        public void ApiSave(string path, int width, int height, CaptureMode mode)
        {
            SyncSources();
            session.MarkDirty();
            session.Save(path, width, height, mode, export.jpgQuality);
            RequestRender();
        }

        /// <summary>画面の一覧と詳細を、外から変えた内容に合わせる。</summary>
        public void ApiRefresh()
        {
            RebuildDetail();
            RequestRender();
        }
    }
}
