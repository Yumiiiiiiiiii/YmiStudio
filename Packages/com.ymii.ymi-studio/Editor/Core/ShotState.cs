using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>撮影セット全体。JsonUtilityで保存できる値だけを持つ。</summary>
    [Serializable]
    public class ShotState
    {
        // 2人ポーズ
        public string duoId = "";
        public List<Contact> contacts = new List<Contact>();
        public bool autoDistance = true;
        public Vector3 gazePoint = new Vector3(0, 1.1f, 1f);
        public int focusActor = -1;                  // ピント。-1 は2人の中間
        public List<CameraSlot> cameras = new List<CameraSlot>();
        public int version = 1;
        public List<ActorState> actors = new List<ActorState> { new ActorState() };
        public BackgroundState background = new BackgroundState();
        public LightingState lighting = new LightingState();
        public CameraState camera = new CameraState();
        public PostState post = new PostState();
        public ShadowState shadow = new ShadowState();
        public FaceState face = new FaceState();
        public WindState wind = new WindState();

        public ShotState Clone() => JsonUtility.FromJson<ShotState>(JsonUtility.ToJson(this));
    }

    [Serializable]
    public class ActorState
    {
        public string poseId = "natural_stand";
        public bool mirror;
        public UserPose userPose;            // poseId == "user" のとき使用
        public string clipPath = "";         // poseId == "clip" のとき使用
        public float clipTime;
        public Mmd.MmdSettings mmd = new Mmd.MmdSettings();   // poseId == "mmd" のとき clipPath/clipTime と使う

        public string expressionId = "smile";
        public float expressionWeight = 1f;
        public List<ShapeOverride> shapes = new List<ShapeOverride>();

        public string handLeft = "";         // 空ならポーズの指定に従う
        public string handRight = "";

        public Vector3 position;
        public float yaw;
        public float scale = 1f;              // 撮影上の大きさ(元アバターは変わらない)
        public float crouch;                  // 腰を落とす量(脚長比)。身長差を合わせる
        public GazeMode gaze;                 // 視線の向け先
        public List<string> locks = new List<string>();                 // 固定している部位
        public List<LockedBone> lockedBones = new List<LockedBone>();
        public List<ShapeOverride> lockedShapes = new List<ShapeOverride>();
        public List<string> lockedShown = new List<string>(), lockedHidden = new List<string>();
        public List<string> exRecent = new List<string>();              // EXメニューで最近使った項目

        // 視線と顔の向き
        public float headToCamera = 0.35f;
        public float eyesToCamera = 1f;
        public float headYaw, headPitch, headRoll;
        public float eyeYaw, eyePitch;

        public List<BoneOffset> boneOffsets = new List<BoneOffset>();
        public Vector3 handLeftOffset, handRightOffset, footLeftOffset, footRightOffset;
        public List<string> hiddenRenderers = new List<string>();
        public List<string> shownRenderers = new List<string>();
        public List<PropState> props = new List<PropState>();
        public List<PartLook> parts = new List<PartLook>();
        public PhysicsState physics = new PhysicsState();
        public RuntimeMode runtimeMode;                              // EXメニューの反映範囲
        public List<FloatOverride> exParams = new List<FloatOverride>();   // EXメニューの値
        public List<string> exFavorites = new List<string>();
        // Play Mode終了時の衣装の状態。EXメニューに接続していない間だけ使う
        public List<string> exHidden = new List<string>(), exShown = new List<string>();
    }

    [Serializable] public class ShapeOverride { public string renderer; public string shape; public float value; }
    [Serializable] public class BoneOffset { public int bone; public Vector3 euler; }

    [Serializable]
    public class UserPose
    {
        public Vector3 bodyPosition;
        public Quaternion bodyRotation = Quaternion.identity;
        public float[] muscles;
    }

    [Serializable]
    public class PropState
    {
        public string id;
        public int attach = -1;              // HumanBodyBones。-1 はワールド
        public Vector3 position;
        public Vector3 euler;
        public float scale = 1f;
    }

    [Serializable]
    public class BackgroundState
    {
        public string id = "studio_white";
        public bool overrideColors;
        public Color color1 = Color.white;
        public Color color2 = Color.gray;
        public float brightness = 1f;
        public float yaw;
        public bool floor = true;
        public bool shadow = true;
        public string imagePath = "";
        public float imageZoom = 1f;
        public Vector2 imageOffset;
    }

    [Serializable]
    public class LightState
    {
        public bool enabled = true;
        public float yaw;        // 0 = カメラ側正面、+はアバターの右側
        public bool world;       // true なら yaw はワールド基準(VMDのライト)。カメラが回っても向きを変えない
        public float pitch = 30f;
        public float intensity = 1f;
        public Color color = Color.white;
        public float temperature = 6500f;
        public bool shadows;
        public float shadowStrength = 0.6f;

        public LightState() { }
        public LightState(float yaw, float pitch, float intensity, float temperature = 6500f, bool shadows = false)
        { this.yaw = yaw; this.pitch = pitch; this.intensity = intensity; this.temperature = temperature; this.shadows = shadows; }
        public LightState Tint(Color c) { color = c; return this; }
        public static LightState Off() => new LightState { enabled = false, intensity = 0 };
    }

    [Serializable]
    public class LightingState
    {
        public string id = "soft_studio";
        public LightState key = new LightState(25, 30, 0.9f, 6000, true);
        public LightState fill = new LightState(-50, 10, 0.25f);
        public LightState rim = new LightState(150, 25, 0.4f);
        public LightState back = LightState.Off();
        public LightState top = LightState.Off();
        public Color ambient = new Color(0.55f, 0.55f, 0.58f);
    }

    [Serializable]
    public class CameraState
    {
        public string framing = "bust";
        public float focalLength = 85f;
        public float yaw;                    // カメラの回り込み角
        public float pitch;                  // +で見下ろし
        public float roll;
        public float zoom = 1f;              // 1より大きいと寄る
        public Vector2 pan;                  // 画面比
        public bool orthographic;
        // 編集ビューから直接置いたカメラ(true の間は構図の自動計算を使わない)
        public bool free;
        public Vector3 position;
        public Vector3 euler;
        public bool locked;
    }

    [Serializable] public class CameraSlot { public string name; public string json; }

    [Serializable]
    public class PostState
    {
        public string id = "natural";
        public float exposure;               // EV
        public bool autoExposure = true;     // アバターの白飛びを抑える
        public float contrast = 1f;
        public float saturation = 1f;
        public float temperature;            // -1..1
        public float tint;                   // -1..1
        public Color lift = Color.black;     // シャドウへ加算
        public Color gain = Color.white;     // 乗算
        public float bloom = 0.15f;
        public float bloomThreshold = 0.98f;
        public float vignette = 0.12f;
        public float grain;
        public float chromatic;
        public float sharpen = 0.15f;
        public float dof = 0.5f;             // ボケ量 0..1
        public float focusOffset;            // m
        public float tonemap;                // 0..1 (ACES混合率)
        public float fade;                   // 黒浮き
        public float softness;               // ふんわり
        public float distortion;
        public float fog;
        public Color fogColor = new Color(0.8f, 0.85f, 0.95f);
    }
}
