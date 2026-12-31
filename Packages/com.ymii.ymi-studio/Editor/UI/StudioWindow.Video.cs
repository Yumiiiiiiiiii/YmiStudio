using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    public sealed partial class StudioWindow
    {
        [SerializeField] bool videoMode;
        [SerializeField] string videoJson;
        VideoView video;

        public bool VideoMode => videoMode;
        public string VideoJson { get => videoJson; set => videoJson = value; }
        public VideoView Video => video;
        public float PhotoAspect => export.width / (float)Mathf.Max(1, export.height);
        public List<GameObject> VideoSources => avatars.Where(a => a != null).ToList();
        /// <summary>実際に撮る対象。EXに接続中のアバターは実行中の写し(Template)を使う。</summary>
        public List<GameObject> VideoRenderSources => avatars.Select((a, i) => a == null ? null : RuntimeOf(i)?.Template ?? a).Where(a => a != null).ToList();
        public bool ExConnected => VideoSources.Count > 0 && Enumerable.Range(0, avatars.Count).Any(i => RuntimeOf(i) != null);

        /// <summary>写真と動画を切り替える。それぞれの設定は残る。</summary>
        public void SetVideoMode(bool on)
        {
            if (videoMode == on) return;
            playing = false;
            if (video != null && !on) video.Play(false);
            videoMode = on;
            CreateGUI();
        }

        void BuildVideoGUI(VisualElement root)
        {
            if (video == null) video = new VideoView(this);
            previewImage = null;
            var container = new IMGUIContainer(() => video?.OnGUI(new Rect(0, 0, rootVisualElement.layout.width, rootVisualElement.layout.height)));
            container.style.flexGrow = 1;
            container.focusable = true;
            root.Add(container);
            container.Focus();
        }

        void DisposeVideo()
        {
            video?.Dispose();
            video = null;
        }

        public void UseAvatars(List<GameObject> found)
        {
            DisconnectAll();
            avatars = found;
            lookOwners = new List<GameObject>(found);
            SyncSources();
        }

        /// <summary>タイムラインのEX値を実行中のアバターへ反映する(Play Modeで接続中のみ)。</summary>
        public void ApplyVideoRuntime(FrameInfo info)
        {
            for (int i = 0; i < info.state.actors.Count; i++)
            {
                var runtime = RuntimeOf(i);
                if (runtime == null || !runtime.Ready) continue;
                foreach (var p in info.state.actors[i].exParams)
                    if (runtime.Has(p.name) && !Mathf.Approximately(runtime.Get(p.name), p.value)) runtime.Set(p.name, p.value);
            }
        }
    }
}
