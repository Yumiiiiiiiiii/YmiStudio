---
name: ymi-motion-cleanup
description: Ymi Studio に読み込んだ MMD(VMD)モーションや、動きが硬いモーションを整える手順。
---

# モーションの後処理

## MMD (VMD)

1. `mmd_inspect` で、どのボーンにキーがあるかを確認する。手首・指・肩のキーが無いモーションは、
   どう後処理しても硬く見える。内蔵の演技に置き換えるほうがよい。
2. 指のキーが無い手は、自動で脱力した形になる(`relaxedHands`)。
3. `mmd_update_settings` で接地(`footLock`, `ground`)、腕のめり込み(`armAvoid`, `armSpread`)を調整する。
4. `ymi-motion-review` の手順で確認する。

## できないこと

速度・加速度の自動平滑化、曲線の編集、ボーン単位の軌道調整の MCP ツールは、まだ無い。
あると言ったり、実行したことにしたりしない。
