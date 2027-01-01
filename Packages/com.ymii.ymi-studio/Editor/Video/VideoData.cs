using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    public enum Interp { Linear, Constant, EaseIn, EaseOut, EaseInOut, Smooth, Bezier }
    public enum Transition { Cut, Crossfade, FadeBlack, FadeWhite, Wipe, Zoom, Blur }

    /// <summary>1つのキー。値は1〜4個の数値、または文字列(表情など)。</summary>
    [Serializable]
    public class Key
    {
        public int frame;
        public float[] v;
        public string s = "";
        public Interp interp = Interp.Smooth;   // このキーから次のキーまで
        public float inTan, outTan;             // Bezier用。値/秒
        public bool broken;                     // 左右の接線を別々に扱う
        public Key Clone() => new Key { frame = frame, v = v == null ? null : (float[])v.Clone(), s = s, interp = interp, inTan = inTan, outTan = outTan, broken = broken };
    }

    /// <summary>target は "camera0" "actor0" "scene"。channel は Channels の名前。</summary>
    [Serializable]
    public class Track
    {
        public string target, channel;
        public bool muted, solo, locked;
        public List<Key> keys = new List<Key>();
    }

    /// <summary>アバターの動き1区間。kind: pose / motion / anim / user。</summary>
    [Serializable]
    public class Clip
    {
        public int actor;
        public string kind = "pose";
        public string id = "natural_stand";
        public int start, length = 90, blend = 15;   // フレーム
        public float speed = 1f, strength = 1f, offset;  // offset はクリップ内の開始秒
        public bool mirror, loop;
        public string parts = "all";                 // all / upper / arms / head / legs
        public UserPose userPose;
        public Mmd.MmdSettings mmd = new Mmd.MmdSettings();   // kind == "mmd"。id は本体VMD/VPDのパス
        public int End => start + length;
    }

    /// <summary>2人の接触。開始と終了は fade フレームかけて効かせる。</summary>
    [Serializable]
    public class ContactSpan
    {
        public Contact contact = new Contact();
        public int start, end = 90, fade = 10;
    }

    [Serializable]
    public class Cut
    {
        public int frame;
        public int camera;
        public Transition transition;
        public int duration = 15;
    }

    [Serializable]
    public class AudioItem
    {
        public string path = "";
        public float start;              // 秒
        public float trim;               // 元音声の開始位置(秒)
        public float length;             // 0 なら最後まで
        public float volume = 1f, fadeIn, fadeOut;
        public bool mute, loop;
        public int lipActor = -1;        // 口を動かすアバター。-1 はなし
        public float lipStrength = 1f;
    }

    [Serializable] public class Marker { public int frame; public string name; }

    [Serializable]
    public class AutoMotion
    {
        public bool blink = true, breath = true, head = true, eyes = true, sway, shoulders, fingers, face;
        public float strength = 1f, speed = 1f, frequency = 1f, randomness = 0.5f;
        public int seed = 1;
    }

    [Serializable]
    public class OutputSettings
    {
        public int width = 1920, height = 1080;
        public int fpsNum = 30, fpsDen = 1;
        public string format = "mp4";      // mp4 mov webm gif png pngalpha
        public string codec = "h264";      // h264 hevc av1 vp9 prores
        public string encoder = "cpu";     // cpu nvenc qsv amf
        public int quality = 18;           // CRF / CQ
        public int bitrate;                // Mbps。0 なら品質指定
        public bool tenBit;
        public int gop = 60;
        public int motionBlur = 1;         // 1フレームあたりのサンプル数
        public bool supersample = true;
        public int start, end;             // end=0 なら最後まで
        public string folder = "";
        public string name = "video";

        static readonly string[] Formats = { "mp4", "mov", "webm", "gif", "png", "pngalpha" };
        static readonly string[] Codecs = { "h264", "hevc", "av1", "vp9", "prores" };
        static readonly string[] Encoders = { "cpu", "nvenc", "qsv", "amf", "alpha" };

        /// <summary>保存ファイルの値はそのまま FFmpeg の引数とファイル名になるので、決まった値だけを通す。</summary>
        public bool Safe => Array.IndexOf(Formats, format) >= 0 && Array.IndexOf(Codecs, codec) >= 0 && Array.IndexOf(Encoders, encoder) >= 0;

        public void Sanitize()
        {
            if (Array.IndexOf(Formats, format) < 0) format = "mp4";
            if (Array.IndexOf(Codecs, codec) < 0) codec = "h264";
            if (Array.IndexOf(Encoders, encoder) < 0) encoder = "cpu";
            name = (name ?? "").Replace('/', '_').Replace('\\', '_').Replace(':', '_').Trim(' ', '.');
            if (name.Length == 0) name = "video";
        }
    }

    [Serializable]
    public class VideoProject
    {
        public int version = 1;
        public string title = "新しい動画";
        public int fpsNum = 30, fpsDen = 1;
        public int frames = 300;
        public ShotState baseState = new ShotState();
        public List<string> sources = new List<string>();    // GlobalObjectId
        public List<Track> tracks = new List<Track>();
        public List<Clip> clips = new List<Clip>();
        public List<ContactSpan> contacts = new List<ContactSpan>();
        public List<Cut> cuts = new List<Cut>();
        public List<AudioItem> audio = new List<AudioItem>();
        public List<Marker> markers = new List<Marker>();
        public List<AutoMotion> auto = new List<AutoMotion>();
        public OutputSettings output = new OutputSettings();
        public Mmd.MmdCameraSettings mmdCamera = new Mmd.MmdCameraSettings();
        public string mmdLight = "";          // ライト・セルフ影のVMD。空なら照明は動かさない
        public int loopStart, loopEnd;
        public Vector2 exposure;           // 固定露出。x=0 なら開始フレームで測る

        public double Fps => fpsNum / (double)Mathf.Max(1, fpsDen);
        public double Time(double frame) => frame / Fps;
        public int Frame(double seconds) => (int)Math.Round(seconds * Fps);
        public double Duration => frames / Fps;
        public VideoProject Clone() => Parse(JsonUtility.ToJson(this));

        /// <summary>JsonUtility は null の配列を空配列にするので、文字のキー(表情など)は null に戻す。</summary>
        public static VideoProject Parse(string json)
        {
            var p = JsonUtility.FromJson<VideoProject>(json);
            p?.output?.Sanitize();
            if (p?.tracks != null)
                foreach (var t in p.tracks)
                    foreach (var k in t.keys)
                        if (k.v != null && k.v.Length == 0) k.v = null;
            return p;
        }

        public Track Find(string target, string channel) => tracks.FirstOrDefault(t => t.target == target && t.channel == channel);

        public Track Get(string target, string channel)
        {
            var t = Find(target, channel);
            if (t == null) tracks.Add(t = new Track { target = target, channel = channel });
            return t;
        }

        public AutoMotion Auto(int actor)
        {
            while (auto.Count <= actor) auto.Add(new AutoMotion { seed = auto.Count + 1 });
            return auto[actor];
        }

        /// <summary>fps を変えても、秒で見た時刻が変わらないように全フレーム番号を換算する。</summary>
        public void SetFps(int num, int den)
        {
            var ratio = (num / (double)Mathf.Max(1, den)) / Fps;
            int F(int f) => (int)Math.Round(f * ratio);
            foreach (var t in tracks) foreach (var k in t.keys) k.frame = F(k.frame);
            foreach (var c in clips) { c.start = F(c.start); c.length = Mathf.Max(1, F(c.length)); c.blend = F(c.blend); }
            foreach (var c in contacts) { c.start = F(c.start); c.end = F(c.end); c.fade = F(c.fade); }
            foreach (var c in cuts) { c.frame = F(c.frame); c.duration = F(c.duration); }
            foreach (var m in markers) m.frame = F(m.frame);
            frames = Mathf.Max(1, F(frames)); loopStart = F(loopStart); loopEnd = F(loopEnd);
            output.start = F(output.start); output.end = F(output.end);
            fpsNum = num; fpsDen = den;
        }
    }
}
