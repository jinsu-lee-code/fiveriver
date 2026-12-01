using FiveRivers.Combat;
using UnityEditor;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-12-01 (사용자 지시 "손가락 장전 에니메이션 … 검지가 굽혔다가 펴지는거 에서 어색함 … m1장전 할때 모습비교해서"):
    // 구운 M1 장전 동작(Art/Resources/M1_ReloadMotion)의 검지는 클립을 쥐는 동안 혼자 104° 굽고(가운데손가락은 31° 로 펴짐),
    // 55~80% 에 12° 로 곧게 펴져 가리키다가 85% 에 다시 37° 굽었다(게임 쪽 RelaxIndex 가 그 위에 28° 를 굽혔다 풀어 한 번 더).
    // 실제 장전(FM 23-5): 엄지로 클립 맨 위 탄을 눌러 넣는 동안 네 손가락은 함께 클립 앞을 감싸고, 그 뒤 반쯤 쥔 채로 손이 빠진다.
    // → 검지 · 가운데 · 약지 · 새끼를 같은 흐름으로: 쥔 자세 → (18~27%) 클립을 감쌈 → 유지 → (56~66%) 반쯤 쥔 편한 자세 → 유지
    //   → 88% 부터 원래 데이터 그대로 쥔 자세로. 감싼 자세 = 편한 자세(원래 87.5% 프레임)를 1.6 배 굽힌 것. 엄지는 그대로.
    // 같은 날 다시 (사용자 지시 "어떤사람 엄지가 저모양이며 저런식으로 탄을쥐고 장전을 하니"): 클립을 쥐고 누르는 동안(22~60%) 엄지
    // 끝마디가 86° 꺾여 갈고리처럼 솟았다 — 실제로는 끝마디를 거의 편 채 엄지 바닥으로 맨 위 탄을 누른다. 끝마디 86° → 약 15°(×0.18),
    // 가운데 마디 50° → 약 30°(×0.6). (클립 탄 수 8 발은 실물 엔블록 클립과 같다 — 5 발은 모신나강 · 스프링필드의 장전용 클립.)
    // 원본: source/anim/m1_reload_fingers_20261201/M1_ReloadMotion_original.asset — 실행할 때마다 원본에서 다시 계산한다(여러 번 실행해도 같다).
    public static class M1ReloadFingers20261201
    {
        const string AssetPath = "Assets/_Project/Art/Resources/M1_ReloadMotion.asset";
        const string OriginalPath = "../source/anim/m1_reload_fingers_20261201/M1_ReloadMotion_original.asset";
        public const float ThumbIn0 = .20f, ThumbIn1 = .26f, ThumbOut0 = .64f, ThumbOut1 = .72f, ThumbTipShare = .18f, ThumbMidShare = .6f;
        public const float HoldIn0 = .18f, HoldIn1 = .27f, Release0 = .56f, Release1 = .66f, Back = .88f, RelaxRef = .875f, HoldCurl = 1.6f;

        [MenuItem("FiveRivers/Setup/M1 Reload Fingers 20261201")]
        public static string Apply()
        {
            // 늘 원본에서 시작한다
            if (System.IO.File.Exists(OriginalPath)) { System.IO.File.Copy(OriginalPath, AssetPath, true); AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate); }
            var m = AssetDatabase.LoadAssetAtPath<M1ReloadMotion>(AssetPath);
            if (m == null || !m.IsValid) return "missing or invalid " + AssetPath;
            int n = m.frames + 1, changed = 0;
            for (int b = 0; b < m.bones.Length; b++)
            {
                string name = m.bones[b];
                if (name.StartsWith("finger1-2") || name.StartsWith("finger1-3"))
                {
                    int r = b * n; var g0 = m.boneRotation[r];
                    float share = name.StartsWith("finger1-3") ? ThumbTipShare : ThumbMidShare;
                    for (int f = 0; f < n; f++)
                    {
                        float p = f / (float)m.frames;
                        float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ThumbIn0, ThumbIn1, p)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ThumbOut0, ThumbOut1, p)));
                        if (w <= 0f) continue;
                        var orig = m.boneRotation[r + f];
                        m.boneRotation[r + f] = Quaternion.Slerp(orig, Quaternion.Slerp(g0, orig, share), w);
                        changed++;
                    }
                    continue;
                }
                bool finger = name.StartsWith("finger2") || name.StartsWith("finger3") || name.StartsWith("finger4") || name.StartsWith("finger5");
                if (!finger) continue;
                int row = b * n;
                var grip = m.boneRotation[row];
                var relax = m.boneRotation[row + Mathf.RoundToInt(RelaxRef * m.frames)];
                var hold = Quaternion.SlerpUnclamped(grip, relax, HoldCurl);
                for (int f = 0; f < n; f++)
                {
                    float p = f / (float)m.frames;
                    if (p >= Back) break;
                    float wHold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HoldIn0, HoldIn1, p));
                    float wRelease = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Release0, Release1, p));
                    m.boneRotation[row + f] = Quaternion.Slerp(Quaternion.Slerp(grip, hold, wHold), relax, wRelease);
                    changed++;
                }
            }
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            Debug.Log($"[M1ReloadFingers] {changed} finger keys rewritten");
            return changed + " keys";
        }
    }
}
