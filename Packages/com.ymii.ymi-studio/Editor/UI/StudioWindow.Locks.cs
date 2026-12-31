using UnityEngine.UIElements;

namespace Ymi.PhotoStudio
{
    public sealed partial class StudioWindow
    {
        void LockPanel(VisualElement p)
        {
            Controls.Header(p, $"部位のロック(Avatar {(char)('A' + actorIndex)})");
            Controls.Note(p, "ロックした部位は、ポーズ・2人ポーズ・視線・EXメニューを変えても今のまま残ります。衣装は表示・非表示だけを固定し、色や形の変化は固定しません(「全身」にも衣装は含みません)。髪や揺れ物は「揺れ物」タブの固定を使います。");
            VisualElement row = null;
            var count = 0;
            foreach (var (id, name) in PartLocks.Parts)
            {
                if (count++ % 3 == 0) row = Controls.Row(p);
                var part = id;
                Controls.Toggle(row, name, Actor.locks.Contains(part), v =>
                {
                    EnsureRig();
                    if (actorIndex >= session.Rigs.Count) return;
                    Edit("lock-" + part, () => PartLocks.Set(session.Rigs[actorIndex], Actor, part, v));
                    RebuildDetail();
                });
            }
        }
    }
}
