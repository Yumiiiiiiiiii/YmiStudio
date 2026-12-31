using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    // 影・質感・顔ライト・揺れ物の保存データ。既定値は「何も変えない」になっている。

    [Serializable] public class PropEdit { public string name; public float value; public Color color; public bool isColor; }

    [Serializable]
    public class PartLook
    {
        public string part;              // Rendererのパス#スロット
        public int category = -1;        // 手動分類。-1は自動
        public bool castOff;
        public int receive = -1;         // -1:元のまま 0:受けない 1:受ける
        public List<PropEdit> edits = new List<PropEdit>();
    }

    [Serializable] public class ShadowRule { public bool enabled = true; public int receivers; public int casters; }  // PartCategoryのビット

    [Serializable]
    public class ShadowState
    {
        public bool soft = true;
        public float strength = 1f;      // ライトの影の濃さに掛ける
        public int resolution = 4096;
        public float bias = 0.01f;
        public float normalBias = 0.1f;
        public float distance;           // 0は自動
        public int cascades;             // 0はプロジェクト設定のまま
        public float ambient = 1f;
        public float indirect = 1f;
        public bool avatarNoReceive;     // アバターの影は床だけに落ちる
        public bool backgroundNoCast;
        public float ao;
        public float aoRadius = 0.015f;
        public float contact;
        public List<ShadowRule> rules = new List<ShadowRule>();
    }

    [Serializable]
    public class FaceState
    {
        public float brightness, eyes, cheeks, nose, chin;  // -1..1 (顔の範囲だけの明るさ)
        public float temperature;                           // -1..1
        public float shadowReduce;                          // 0..1 顔の影を薄くする
        public float fill;                                  // 0..1 方向つきの補助光(合成)
        public float fillYaw = -35f;
        public float bangs;                                 // 0..1 前髪の影を軽減
    }

    [Serializable] public class BonePose { public string bone; public Quaternion rotation; }
    [Serializable] public class FloatOverride { public string name; public float value; }
    [Serializable] public class CurveOverride { public string name; public AnimationCurve curve; }

    [Serializable]
    public class ChainSet
    {
        public string id;
        public int category = -1;
        public int mode;                 // 0:シミュレーション 1:物理なし 2:固定
        public float wind = 1f;
        public bool soft;                // 胸・頬などを利用者が明示的に揺らす
        public Vector3 bend;             // x:前後 y:左右 z:ねじり (チェーン全体の角度)
        public List<FloatOverride> values = new List<FloatOverride>();
        public List<CurveOverride> curves = new List<CurveOverride>();
        public List<BonePose> pose = new List<BonePose>();
    }

    [Serializable]
    public class PhotoCollider
    {
        public bool enabled = true;
        public int bone = -1;            // HumanBodyBones。-1はワールド
        public int shape;                // 0:球 1:カプセル 2:平面
        public Vector3 position;         // ボーンから、アバターの向き基準(m)
        public Vector3 euler;
        public float radius = 0.08f;
        public float height;
        public bool inside;
    }

    [Serializable]
    public class PhysicsState
    {
        public bool enabled;
        public int frame = 120;
        public float gravityScale = 1f;
        public float damping = 1f;
        public bool avatarColliders = true;
        public List<string> disabledColliders = new List<string>();
        public List<ChainSet> chains = new List<ChainSet>();
        public List<PhotoCollider> colliders = new List<PhotoCollider>();
        public List<int> favorites = new List<int>();
    }

    [Serializable]
    public class WindSource
    {
        public bool enabled = true;
        public int type;                 // 0:方向 1:放射 2:点 3:渦
        public float yaw, pitch;
        public float strength = 0.3f;
        public Vector3 position = new Vector3(0, 1, 1);
        public float radius = 2f;
    }

    [Serializable]
    public class WindState
    {
        public float gust = 0.3f;
        public float turbulence = 0.2f;
        public float period = 2f;
        public int seed = 1;
        public List<WindSource> sources = new List<WindSource>();
    }
}
