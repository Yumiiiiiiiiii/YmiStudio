using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ymi.PhotoStudio
{
    /// <summary>
    /// Modular Avatar などの非破壊の仕組みを、NDMF の手動ベイクで反映した複製を作る。
    /// 元のアバターは変えない。複製はシーンに残り、生成アセットは NDMF が Assets/ZZZ_GeneratedAssets に保存する。
    /// </summary>
    public static class AvatarBake
    {
        public const string Suffix = " (Ymi Bake)";

        // NDMF が無いプロジェクトでも動くように、参照を持たずに呼ぶ
        static Type Processor => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("nadena.dev.ndmf.AvatarProcessor")).FirstOrDefault(t => t != null);

        public static bool Available => Processor != null;

        /// <summary>撮影の複製では反映できない MA の部品が付いているか。</summary>
        public static bool Needed(GameObject source) => source != null && source.GetComponentsInChildren<MonoBehaviour>(true)
            .Any(m => m != null && (m.GetType().Name == "ModularAvatarObjectToggle" || m.GetType().Name == "ModularAvatarShapeChanger" || m.GetType().Name == "ModularAvatarScaleAdjuster"));

        public static GameObject Bake(GameObject source)
        {
            var error = AvatarRig.Validate(source);
            if (error != null) throw new InvalidOperationException(error);
            var method = Processor?.GetMethods().FirstOrDefault(m => m.Name == "ManualProcessAvatar" && m.GetParameters().Length == 2);
            if (method == null) throw new InvalidOperationException("NDMF が見つかりません。Modular Avatar を導入したプロジェクトで使ってください。");
            var baked = method.Invoke(null, new object[] { source, null }) as GameObject;
            if (baked == null) throw new InvalidOperationException("ビルドした複製を作れませんでした。");
            baked.name = source.name + Suffix;
            Undo.RegisterCreatedObjectUndo(baked, "Ymi Studio MAを反映した複製");
            return baked;
        }
    }
}
