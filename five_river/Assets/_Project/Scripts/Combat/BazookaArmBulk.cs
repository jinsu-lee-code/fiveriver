using UnityEngine;

namespace FiveRivers.Combat
{
    // 2026-11-18 사용자 지적 "1인칭 바주카 팔 · 손이 M1에 비해 너무 얇다".
    // 측정(source/unity_staging_20261118/task1_measure): 납품 팔 SK_CH_ROK_Arms 의 아래팔은 손바닥보다 가늘다(가운데 7.5 x 6.3 cm,
    // 손목 쪽 7.2 x 4.9 cm, 손바닥 폭 9.1 cm — 팔 배율 전). M1 은 손보다 굵은 헐렁한 천 소매 관(손의 1.1~1.4배)이라 같은 굵기로 읽히지
    // 않는다. 팔 전체 배율(BazookaPresentation.armScale)은 손까지 같이 키우므로 이 비율을 바꾸지 못한다.
    // 여기서는 메시의 기준 자세(바인드 공간)에서 아래팔 소매만 뼈 축 둘레로 부풀린다: 새 반지름 = sqrt((r * gain)^2 + pad(t)^2).
    // 얇은 쪽(두께)이 더 많이 늘어 단면이 둥근 천 소매에 가까워진다. 손(손 · 손가락 가중치가 큰 정점)은 움직이지 않는다.
    // 뼈대 · 바인드 포즈 · UV · 가중치는 그대로라 애니메이션 · FitArm · 소매 텍스처(BazookaSleeveSetup)는 바뀌지 않는다.
    // 표시 전용. 회차 상태가 없다(메시는 한 번 만들고 끝까지 같음).
    public sealed class BazookaArmBulk : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer[] arms;
        [Tooltip("아래팔 위치 t(0 팔꿈치 · 1 손목, 메시 기준 자세)마다 더하는 소매 두께(m, 팔 배율 전). 첫 · 끝 키 밖은 건드리지 않는다.")]
        [SerializeField] AnimationCurve pad = DefaultPad();
        [Tooltip("원래 반지름에 곱하는 배율. 1 이면 pad 만 더한다.")]
        [SerializeField, Range(.9f, 1.3f)] float gain = 1f;
        [Tooltip("손 · 손가락 뼈 가중치가 이 값부터 줄여 skinTo 에서 0 (손목의 소매 끝 접힘은 .30~.45, 손 피부는 .45 이상)")]
        [SerializeField, Range(0f, 1f)] float skinFrom = .40f;
        [SerializeField, Range(0f, 1f)] float skinTo = .60f;
        // 2026-11-29 (사용자 지시 "바주카 손도 너무 굵고"): 11-27 에 소매를 걷어 아래팔이 맨살이 됐는데(BALANCE 4-8, 띠는 f 0.14 에서 끝남)
        // 긴 소매용 두께(pad, f 0.25~1.0 에 3.1~2.4 cm)가 맨살 위에 그대로 더해지고 있었다. 실측(왼팔 메시 단위 둘레, 손바닥 폭 8.8 cm 라
        // 사람 치수와 바로 비교됨, 게임에서는 x1.9): f 0.5 22.4 → 29.8 cm, f 0.86 15.0 → 22.2 cm(+48 %) — 사람은 약 25 · 18 cm.
        // 걷은 소매에서는 rolledPad 만 더한다: 팔꿈치 쪽 절반에만 1.2 cm(가운데 22.4 → 23.7 · 가장 굵은 곳 24.8 → 25.7 cm, 사람 약 25 · 27 cm),
        // 손목 쪽(f 0.85 부터)은 원본 그대로(15.0 · 13.5 cm). 손목까지 1.5~2 cm 를 더해 봤더니 손과 만나는 자리에 턱이 생겨 뺐다.
        [SerializeField] bool sleevesRolled = true;
        [SerializeField] AnimationCurve rolledPad = DefaultRolledPad();
        // 2026-11-29 (사용자 지시 "손도 너무크고 사람손이라고 느껴지는 요소가 적은거 같으니까 고치고"): 맨살 팔뚝이 손목 4.5 cm 앞
        // (f 0.73~0.80)에서 반지름 3.3 → 2.5 cm 로 한 번에 꺼지며 손 쪽을 보는 턱이 있었다(옛 소매 끝단 자리, 메시 실측). 장전 때
        // 왼손이 화면에 다 들어오면 살색 소매 끝처럼 보였다. 손목 굵기(wristRadius)를 넘는 만큼만 f stepFrom 부터 서서히 줄여
        // stepTo~stepUntil 에서 stepKeep 배만 남긴다. 움직인 곳의 노멀은 다시 계산한다(턱의 노멀이 남으면 그늘 줄이 그대로 보인다).
        [SerializeField] bool easeWristStep = true;
        [SerializeField, Range(0f, 1f)] float stepFrom = .66f, stepTo = .78f, stepUntil = .80f;   // (전 .45 / .74: 손목을 굵힌 뒤로는 가운데까지 깎을 까닭이 없다 — f 0.7 둘레가 16.1 cm 로 꺼져 모래시계 모양이었다, 지금 18.9)
        [SerializeField, Min(0f)] float wristRadius = .025f;
        // (.3 · .12 로는 턱 자리에 가는 금이 남았다: 팔뚝 관의 끝과 손목 살은 서로 다른 껍질이라, 끝 테두리가 손목 살 위에 1~5 mm
        // 떠 있으면 그 틈이 어두운 줄로 보인다. 0 = 끝 테두리를 그 방향의 손목 살 굵기에 그대로 붙인다 — ArmBulk.EaseWristStep)
        [SerializeField, Range(0f, 1f)] float stepKeep = 0f;

        // 2026-11-29 (사용자 지시 "바주카 손이 아직도 팔하고 언밸런스 한 부분 이 있는데 그런 부분도 마저 수정해"): 같은 자로 잰 메시 치수
        // (팔 배율 전, 손바닥 폭 8.8 cm — 어른 손 8.5 cm 와 같은 크기)와 어른 팔:
        //   손목 둘레 14.6 cm(어른 17) · 팔뚝 가장 굵은 곳 26.3 + 걷은 소매 두께 → 27 cm(어른 26~28) · 손가락 가운데 마디 지름 1.65 cm(어른 1.8~2.0)
        //   · 손 길이 17 cm(어른 19) · 아래팔 길이 19.9 cm(어른 25~27).
        // 팔뚝은 어른 굵기인데 손목이 19 % 가늘고 손가락이 13 % 가늘어, 가는 손목에서 16 cm 만에 팔뚝 굵기로 부푸는 병 모양 팔에
        // 아이 손이 달린 것처럼 보였다. 손 길이(17 cm)에 맞춰 어른 비율의 0.95배를 목표로:
        //   - 손목(f 0.86~1.0)을 축 둘레로 wristFill 배(둘레 14.6 → 16.3 cm, 같은 자로 잰 볼록 둘레), f wristFillFrom 과 손바닥 뿌리(f 1.14)에서 1배로 풀림
        //   - 손가락 마디를 뼈 둘레로 fingerGirth 배(지름 1.65 → 약 1.8 cm), 손바닥과 만나는 곳은 손가락 가중치만큼만
        //   - 맨살 팔뚝에 더하던 걷은 소매 두께(rolledPad 1.2 cm)는 0 으로: 가장 굵은 곳 27 → 26.3 cm(f 0.2), 가운데 23.7 → 22.5 cm
        // 뼈 · UV · 가중치 · 텍스처는 그대로. Awake 에서 한 번.
        [SerializeField, Range(1f, 1.4f)] float wristFill = 1.12f;
        [SerializeField, Range(0f, 1f)] float wristFillFrom = .70f;
        [SerializeField, Range(1f, 1.3f)] float fingerGirth = 1.10f;
        // 2026-11-29 (사용자 지시 "바주카를 손으로 잡는다가 아니라 대고만있다 느낌이라 그거 고쳐놔"): 손잡이를 감아쥐게 하자 엄지가 손잡이
        // 뒷면(카메라 쪽)을 가로지르며 화면에서 가장 가까운 손가락이 되어, 다른 손가락과 같은 1.1배로는 굵은 막대처럼 보였다. 엄지만 따로.
        [SerializeField, Range(.8f, 1.3f)] float thumbGirth = .92f;
        [SerializeField] bool rebindTorso = true;
        [Tooltip("몸통 뼈에 주로 붙어 있던 어깨 살을 위팔 관절에서 이만큼만 남기고 오므린다(1 그대로 · 0 한 점)")]
        [SerializeField, Range(0f, 1f)] float torsoKeep = .25f;
        // 2026-11-30 (상업용 수준 다듬기, 검수 "오른 소매 끝이 구겨진 덩어리처럼 보인다"): 소매 끝단(아래팔 45~90 %)이 종처럼 벌어져
        // (축에서 최대 7.8 cm, 팔 중간 4.7 cm) 1인칭 오른쪽 아래에 구겨진 천으로 보였다. 팔 중간 굵기의 이 배수 안으로 오므린다(0 = 끔).
        [SerializeField, Min(0f)] float cuffCap = 1.2f;

        // 2026-11-29 (사용자 지시 "바주카 손하고 아래팔 고쳐놔"): 굵기를 맞춘 뒤에도 길이는 뼈 그대로라 아래팔 19.9 cm(관절 사이,
        // 어른 24~26) · 손 16.7 cm(손목 관절 → 가운데손가락 끝, 어른 18~19)로 짧았다. 손가락은 특히 마디 사이가 짧다(가운데손가락
        // 세 마디 6.7 cm, 어른 약 8.5). 굵기만 어른인 짧은 손 · 팔이라 뭉툭한 아이 손 · 짧은 팔뚝으로 읽혔다.
        // 바인드 공간에서 뼈를 늘인다: 손목 관절을 팔꿈치에서 forearmLength 배, 손가락 뿌리 관절을 손목에서 palmLength 배, 손가락 마디
        // 사이를 fingerLength 배(엄지는 thumbLength 배)로. 살은 그 마디 안에서 고르게 늘어난다(관절에 몰려 늘어나지 않는다). 메시 정점 ·
        // 바인드 포즈 · 뼈의 기준 위치를 같이 옮겨 기준 자세에서 그대로 맞고, 애니메이터가 뼈 위치를 다시 써도 매 LateUpdate 에
        // 늘인 길이로 되돌린다(BazookaPresentation 의 팔 맞춤 · 손가락 감기보다 먼저 — 실행 순서 0 < 80 · 200).
        [SerializeField, Range(1f, 1.4f)] float forearmLength = 1.22f;
        [SerializeField, Range(1f, 1.3f)] float palmLength = 1.06f;
        [SerializeField, Range(1f, 1.4f)] float fingerLength = 1.22f;
        [SerializeField, Range(1f, 1.4f)] float thumbLength = 1f;   // (1.12 는 감아쥔 엄지가 손잡이 너머로 길게 뻗었다)

        Mesh[] sources, built;
        Bounds[] sourceBounds;
        readonly System.Collections.Generic.Dictionary<Transform, Vector3> restPositions = new System.Collections.Generic.Dictionary<Transform, Vector3>();
        readonly System.Collections.Generic.Dictionary<Transform, Vector3> stretched = new System.Collections.Generic.Dictionary<Transform, Vector3>();

        public static AnimationCurve DefaultPad() => new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(.12f, 0f),          // 팔꿈치의 걷어 올린 소매 뭉치(이미 13 cm)는 그대로
            new Keyframe(.25f, .031f), new Keyframe(.70f, .031f),  // 아래팔: 7.5x6.3 → 9.7x8.7 cm (팔 배율 전)
            new Keyframe(1f, .024f), new Keyframe(1.15f, .024f));   // 손목 쪽 소매 끝: 7.2x4.9 → 8.9x7.3 cm

        // 2026-11-29 (사용자 지시 "바주카 손이 아직도 팔하고 언밸런스"): 팔꿈치 쪽 절반에 더하던 1.2 cm 를 0 으로 — 원본 메시가 이미
        // 어른 팔뚝 굵기(f 0.2 에 26.3 cm)라, 더하면 작아진 손(17 cm)에 비해 팔뚝만 굵었다. 곡선은 남겨 둔다(인스펙터에서 조절).
        public static AnimationCurve DefaultRolledPad() => new AnimationCurve(
            new Keyframe(0f, 0f), new Keyframe(.12f, 0f),          // 접힌 띠(f 0.14 까지)는 그대로
            new Keyframe(.25f, 0f), new Keyframe(.55f, 0f),        // 맨살 아래팔의 팔꿈치 쪽 절반 (전 .012)
            new Keyframe(.85f, 0f), new Keyframe(1.15f, 0f));       // 손목 쪽은 원본 그대로

        void Awake() => Build();

        void OnDestroy() => Release();

        // 애니메이터가 이번 프레임에 뼈 위치를 썼으면 늘인 길이로 되돌린다(안 썼으면 같은 값을 다시 쓸 뿐).
        void LateUpdate()
        {
            // (성능 리뷰: 매 프레임 Dictionary 를 돌지 않고 Build 가 만든 배열 두 개로)
            for (int i = 0; i < stretchedBones.Length; i++) if (stretchedBones[i] != null) stretchedBones[i].localPosition = stretchedPositions[i];
        }

        Transform[] stretchedBones = System.Array.Empty<Transform>();
        Vector3[] stretchedPositions = System.Array.Empty<Vector3>();

        void CacheStretched()
        {
            stretchedBones = new Transform[stretched.Count];
            stretchedPositions = new Vector3[stretched.Count];
            int i = 0;
            foreach (var kv in stretched) { stretchedBones[i] = kv.Key; stretchedPositions[i] = kv.Value; i++; }
        }

#if UNITY_EDITOR
        // 플레이 중 인스펙터에서 값을 바꾸면 바로 다시 만든다.
        void OnValidate()
        {
            if (Application.isPlaying && built != null) Build();
        }
#endif

        void Build()
        {
            if (arms == null) return;
            if (sources == null || sources.Length != arms.Length)
            {
                sources = new Mesh[arms.Length];
                built = new Mesh[arms.Length];
                sourceBounds = new Bounds[arms.Length];
            }
            for (int i = 0; i < arms.Length; i++)
            {
                var skin = arms[i];
                if (skin == null) continue;
                if (sources[i] == null)
                {
                    sources[i] = skin.sharedMesh;
                    sourceBounds[i] = skin.localBounds;
                }
                var source = sources[i];
                if (source == null || !source.isReadable)
                {
                    Debug.LogWarning("BazookaArmBulk: arm mesh is missing or not readable.", this);
                    continue;
                }
                var bones = skin.bones;
                var names = new string[bones.Length];
                for (int b = 0; b < bones.Length; b++) names[b] = bones[b] != null ? bones[b].name : "";
                var moved = ArmBulk.Apply(source.vertices, source.boneWeights, names, source.bindposes, sleevesRolled ? rolledPad : pad, gain, skinFrom, skinTo, out float maxMove);   // 2026-11-29 (사용자 지시 "바주카 손도 너무 굵고")
                if (moved == null)
                {
                    Debug.LogWarning($"BazookaArmBulk: no forearm/hand bones or unexpected units on {skin.name}.", this);
                    continue;
                }
                if (built[i] == null)
                {
                    built[i] = Instantiate(source);
                    built[i].name = source.name + "_Bulk";
                }
                // 2026-11-29 (사용자 지시 "바주카 손이 아직도 팔하고 언밸런스"): 손목을 굵히고(턱을 펴기 전에: 턱은 굵어진 손목에 붙는다)
                // 손가락을 굵힌다
                if (sleevesRolled && wristFill > 1f) ArmBulk.FillWrist(moved, source.boneWeights, names, source.bindposes, wristFillFrom, .86f, 1f, 1.14f, wristFill);
                if (fingerGirth != 1f || thumbGirth != 1f) ArmBulk.ThickenFingers(moved, source.boneWeights, names, source.bindposes, fingerGirth, thumbGirth);
                // 2026-11-29 (사용자 지시 "손도 너무크고 사람손이라고 느껴지는 요소가 적은거"): 손목 앞 턱을 편다(한 번, Awake 에서만)
                bool[] eased = sleevesRolled && easeWristStep
                    ? ArmBulk.EaseWristStep(moved, source.boneWeights, names, source.bindposes, stepFrom, stepTo, stepUntil, wristRadius, stepKeep, skinFrom, skinTo) : null;
                built[i].vertices = moved;
                if (eased != null)
                {
                    var original = source.vertices;
                    var normals = ArmBulk.SmoothNormals(moved, original, source.triangles, source.normals, eased);
                    ArmBulk.RadialNormals(normals, moved, eased, source.boneWeights, names, source.bindposes, stepTo - .06f, stepTo, stepUntil + .08f);
                    built[i].normals = normals;
                    for (int v = 0; v < moved.Length; v++) maxMove = Mathf.Max(maxMove, (moved[v] - original[v]).magnitude);
                }
                else built[i].normals = source.normals;
                if (eased == null) { var o = source.vertices; for (int v = 0; v < moved.Length; v++) maxMove = Mathf.Max(maxMove, (moved[v] - o[v]).magnitude); }
                // 2026-11-29 (사용자 지시 "바주카 손하고 아래팔 고쳐놔"): 굵기를 다 맞춘 다음 길이를 늘인다(굵기 계산은 원래 뼈 자리 기준)
                if (ArmBulk.Lengthen(moved, source.boneWeights, names, source.bindposes, forearmLength, palmLength, fingerLength, thumbLength, out var bindposes, out var factor))
                {
                    for (int b = 0; b < bones.Length && b < factor.Length; b++)
                    {
                        if (bones[b] == null || Mathf.Approximately(factor[b], 1f)) continue;
                        if (!restPositions.TryGetValue(bones[b], out var rest)) restPositions[bones[b]] = rest = bones[b].localPosition;
                        stretched[bones[b]] = rest * factor[b];
                        bones[b].localPosition = rest * factor[b];
                    }
                    built[i].vertices = moved;   // (노멀은 늘이기 전 모양의 것: 축 방향으로만 늘어나 거의 같다)
                    built[i].bindposes = bindposes;
                    maxMove += .15f;
                }
                // 2026-11-29 (사용자 지시 "보이는 것 다 고쳐" — 소매의 검은 조각): 팔 메시의 어깨 끝 살이 어깨 · 척추 뼈에 붙어 있어,
                // 위팔만 손 쪽으로 옮기는 1인칭 팔에서는 그 살이 제자리 뼈 쪽으로 길게 늘어나 낫 모양 검은 천으로 보였다.
                // 몸통 뼈(어깨 · 척추 · 목 · 머리 · 엉덩이)에 붙은 가중치를 그 쪽 위팔 뼈로 옮긴다.
                if (rebindTorso)
                {
                    var bw = source.boneWeights;
                    if (ArmBulk.RebindTorso(bw, names, source.boneWeights) > 0)
                    {
                        built[i].boneWeights = bw;
                        // 옮겨 붙이기만 하면 잘린 어깨 끝(열린 소매 끝)이 위팔과 함께 들쭉날쭉 튀어나왔다 → 몸통에 주로 붙어 있던 살을 위팔 관절 쪽으로 오므려 닫는다
                        var verts = built[i].vertices;
                        if (ArmBulk.CloseShoulder(verts, source.boneWeights, names, built[i].bindposes, torsoKeep) > 0) built[i].vertices = verts;
                    }
                }
                if (cuffCap > 0f)
                {
                    var verts = built[i].vertices;
                    if (ArmBulk.TightenCuff(verts, built[i].boneWeights, names, built[i].bindposes, cuffCap) > 0) built[i].vertices = verts;
                }
                built[i].RecalculateBounds();
                skin.sharedMesh = built[i];
                var bounds = sourceBounds[i];
                bounds.Expand(maxMove * 2f);
                skin.localBounds = bounds;
            }
            CacheStretched();
        }

        void Release()
        {
            foreach (var kv in restPositions) if (kv.Key != null) kv.Key.localPosition = kv.Value;
            stretched.Clear();
            CacheStretched();
            if (built == null) return;
            for (int i = 0; i < built.Length; i++)
            {
                if (arms != null && i < arms.Length && arms[i] != null && sources[i] != null)
                {
                    arms[i].sharedMesh = sources[i];
                    arms[i].localBounds = sourceBounds[i];
                }
                if (built[i] != null) Destroy(built[i]);
            }
            built = null;
            sources = null;
        }
    }

    /// <summary>Pure math for <see cref="BazookaArmBulk"/>: radial padding of a forearm in a skinned mesh's bind space.</summary>
    public static class ArmBulk
    {
        // Mesh units are metres for SK_CH_ROK_Arms (forearm .199 m). Anything far outside means a unit mismatch: do nothing.
        public const float MinForearm = .05f, MaxForearm = 1f;

        public static bool FindForearm(string[] boneNames, out int forearm, out int hand)
        {
            forearm = hand = -1;
            if (boneNames == null) return false;
            for (int i = 0; i < boneNames.Length; i++)
            {
                var name = boneNames[i];
                if (string.IsNullOrEmpty(name)) continue;
                if (forearm < 0 && name.Contains("ForeArm")) forearm = i;
                else if (hand < 0 && name.EndsWith("Hand")) hand = i;
            }
            return forearm >= 0 && hand >= 0;
        }

        /// <summary>
        /// The forearm the mesh is actually skinned to (2026-11-18): each arm skin lists the whole skeleton, so the
        /// first "ForeArm" by name was the left one for the right arm too and the right sleeve was never padded.
        /// Picks the ForeArm bone carrying the most vertex weight and the Hand bone of the same side.
        /// </summary>
        public static bool FindForearm(string[] boneNames, BoneWeight[] weights, out int forearm, out int hand)
        {
            forearm = hand = -1;
            if (boneNames == null) return false;
            if (weights == null || weights.Length == 0) return FindForearm(boneNames, out forearm, out hand);
            var total = new float[boneNames.Length];
            void Add(int bone, float w) { if (bone >= 0 && bone < total.Length) total[bone] += w; }
            foreach (var w in weights) { Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3); }
            float best = 0f;
            for (int i = 0; i < boneNames.Length; i++)
                if (!string.IsNullOrEmpty(boneNames[i]) && boneNames[i].Contains("ForeArm") && total[i] > best) { best = total[i]; forearm = i; }
            if (forearm < 0) return FindForearm(boneNames, out forearm, out hand);
            string handName = boneNames[forearm].Replace("ForeArm", "Hand");
            hand = System.Array.IndexOf(boneNames, handName);
            return hand >= 0;
        }

        /// <summary>The bone's joint position in mesh (bind) space.</summary>
        public static Vector3 JointPosition(Matrix4x4 bindpose) => bindpose.inverse.MultiplyPoint3x4(Vector3.zero);

        /// <summary>Total weight of the vertex on hand and finger bones (names containing "Hand").</summary>
        public static float HandWeight(BoneWeight w, string[] boneNames)
        {
            float sum = 0f;
            if (w.weight0 > 0f && IsHand(boneNames, w.boneIndex0)) sum += w.weight0;
            if (w.weight1 > 0f && IsHand(boneNames, w.boneIndex1)) sum += w.weight1;
            if (w.weight2 > 0f && IsHand(boneNames, w.boneIndex2)) sum += w.weight2;
            if (w.weight3 > 0f && IsHand(boneNames, w.boneIndex3)) sum += w.weight3;
            return sum;
        }

        static bool IsHand(string[] names, int index) =>
            index >= 0 && index < names.Length && names[index] != null && names[index].Contains("Hand");

        /// <summary>One vertex. t along elbow→wrist decides the pad; hand weight fades it out over [skinFrom, skinTo].</summary>
        public static Vector3 Pad(Vector3 v, Vector3 elbow, Vector3 wrist, float handWeight, AnimationCurve pad, float gain, float skinFrom, float skinTo)
        {
            if (pad == null || pad.length == 0) return v;
            var axis = wrist - elbow;
            float length = axis.magnitude;
            if (length < 1e-5f) return v;
            axis /= length;
            float along = Vector3.Dot(v - elbow, axis), t = along / length;
            if (t < pad[0].time || t > pad[pad.length - 1].time) return v;
            float keep = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(skinFrom, skinTo, handWeight));
            if (keep <= 0f) return v;
            var centre = elbow + axis * along;
            var radial = v - centre;
            float r = radial.magnitude;
            if (r < 1e-5f) return v;
            float p = Mathf.Max(0f, pad.Evaluate(t)), g = r * gain;
            float target = Mathf.Sqrt(g * g + p * p);
            if (Mathf.Approximately(target, r)) return v;   // no pad here: keep the vertex bit-for-bit
            return centre + radial * (Mathf.Lerp(r, target, keep) / r);
        }

        /// <summary>
        /// 2026-11-29: 손목 앞에서 팔뚝 굵기가 한 번에 꺼지는 턱을 편다. 뼈 축에서 wristRadius 를 넘는 만큼을 t(팔꿈치 0 · 손목 1)
        /// from 에서 1배, to~until 에서 keep 배, until + 0.08 에서 다시 1배로 줄인다. 손 피부(손 가중치 skinTo 이상)는 건드리지 않는다.
        /// vertices 를 그 자리에서 고치고, 움직인 정점 표시를 돌려준다(움직인 것이 없거나 뼈를 못 찾으면 null).
        /// </summary>
        public static bool[] EaseWristStep(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes,
            float from, float to, float until, float wristRadius, float keep, float skinFrom, float skinTo)
        {
            if (vertices == null || weights == null || bindposes == null || weights.Length != vertices.Length) return null;
            if (!FindForearm(boneNames, weights, out int forearm, out int hand) || forearm >= bindposes.Length || hand >= bindposes.Length) return null;
            var elbow = JointPosition(bindposes[forearm]);
            var wrist = JointPosition(bindposes[hand]);
            var axis = wrist - elbow;
            float length = axis.magnitude;
            if (length < MinForearm || length > MaxForearm || to <= from) return null;
            axis /= length;
            // 손목 살의 굵기를 뼈 둘레 방향마다 잰다(턱 바로 뒤 until + 0.02 ~ + 0.12 의 정점, 24 방향 평균). 손목 단면은 납작한
            // 타원(메시 실측 반지름 2.0~2.9 cm)이라 한 가지 반지름으로 누르면 좁은 쪽에서 팔뚝 끝이 살 위에 뜬다.
            const int Bins = 24;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var up = Vector3.Cross(axis, side);
            var profile = new float[Bins]; var count = new int[Bins];
            for (int i = 0; i < vertices.Length; i++)
            {
                float along = Vector3.Dot(vertices[i] - elbow, axis), t = along / length;
                if (t < until + .02f || t > until + .12f) continue;
                var radial = vertices[i] - (elbow + axis * along);
                int b = Bin(radial, side, up, Bins);
                profile[b] += radial.magnitude; count[b]++;
            }
            for (int b = 0; b < Bins; b++) profile[b] = count[b] > 0 ? profile[b] / count[b] + .0004f : -1f;   // (0.4 mm 위: 살과 겹쳐 깜박이지 않게)
            for (int b = 0; b < Bins; b++)
            {
                if (profile[b] >= 0f) continue;
                // 빈 방향: 가장 가까운 잰 방향의 값, 하나도 없으면 wristRadius
                profile[b] = wristRadius;
                for (int d = 1; d <= Bins / 2; d++)
                {
                    int lo = (b - d + Bins) % Bins, hi = (b + d) % Bins;
                    if (count[lo] > 0) { profile[b] = profile[lo]; break; }
                    if (count[hi] > 0) { profile[b] = profile[hi]; break; }
                }
            }
            bool[] moved = null;
            for (int i = 0; i < vertices.Length; i++)
            {
                float along = Vector3.Dot(vertices[i] - elbow, axis), t = along / length;
                if (t <= from || t >= until + .08f) continue;
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(skinFrom, skinTo, HandWeight(weights[i], boneNames)));
                if (fade <= 0f) continue;
                var centre = elbow + axis * along;
                var radial = vertices[i] - centre;
                float r = radial.magnitude;
                // 턱에 가까울수록 그 방향의 손목 살 굵기를 기준으로(멀리서는 wristRadius)
                float around = Mathf.Atan2(Vector3.Dot(radial, up), Vector3.Dot(radial, side)) / (2f * Mathf.PI) * Bins;
                if (around < 0f) around += Bins;
                int b0 = Mathf.FloorToInt(around) % Bins, b1 = (b0 + 1) % Bins;
                float skin = Mathf.Lerp(profile[b0], profile[b1], around - Mathf.Floor(around));
                float wristRadiusHere = Mathf.Lerp(wristRadius, skin, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t)));
                if (r <= wristRadiusHere) continue;
                float k = t <= until ? Mathf.Lerp(1f, keep, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t)))
                                     : Mathf.Lerp(keep, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(until, until + .08f, t)));
                float target = wristRadiusHere + (r - wristRadiusHere) * Mathf.Lerp(1f, k, fade);
                vertices[i] = centre + radial * (target / r);
                if (moved == null) moved = new bool[vertices.Length];
                moved[i] = true;
            }
            return moved;
        }

        /// <summary>
        /// 2026-11-29: 손목을 아래팔 뼈 축 둘레로 굵힌다. t(팔꿈치 0 · 손목 1) from 에서 1배, full~until 에서 scale 배, end 에서 다시 1배
        /// (손바닥 뿌리로 풀림). 가중치와 상관없이 그 구간의 모든 정점(아래팔 끝 · 손목 살 · 손바닥 뿌리). vertices 를 그 자리에서 고친다.
        /// </summary>
        public static bool FillWrist(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes,
            float from, float full, float until, float end, float scale)
        {
            if (vertices == null || weights == null || bindposes == null || weights.Length != vertices.Length) return false;
            if (!FindForearm(boneNames, weights, out int forearm, out int hand) || forearm >= bindposes.Length || hand >= bindposes.Length) return false;
            var elbow = JointPosition(bindposes[forearm]);
            var axis = JointPosition(bindposes[hand]) - elbow;
            float length = axis.magnitude;
            if (length < MinForearm || length > MaxForearm || full <= from || end <= until) return false;
            axis /= length;
            for (int i = 0; i < vertices.Length; i++)
            {
                float along = Vector3.Dot(vertices[i] - elbow, axis), t = along / length;
                if (t <= from || t >= end) continue;
                float w = t < full ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, full, t)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(until, end, t));
                var centre = elbow + axis * along;
                vertices[i] = centre + (vertices[i] - centre) * Mathf.Lerp(1f, scale, w);
            }
            return true;
        }

        static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        /// <summary>
        /// 2026-11-29: 아래팔 · 손바닥 · 손가락 뼈를 바인드 공간에서 늘인다. 손목 관절은 팔꿈치에서 forearm 배, 손가락 뿌리(엄지 뿌리 포함)는
        /// 손목에서 palm 배, 그 뒤 마디 사이는 finger 배(엄지 thumb 배). 뼈 b 의 관절이 옮겨 간 거리 d[b] 로 바인드 포즈를 고치고
        /// (B' = B · T(−d)), 정점은 가중치를 준 뼈마다 그 뼈 마디 안에서 고르게 늘어난 자리로(마디 시작 d[b] → 끝 d[다음]) 옮긴다.
        /// 끝 마디(3) 너머 손끝 살은 같은 비율로 계속 늘어난다. vertices 를 그 자리에서 고친다. factor[b] = 뼈 b 의 부모 기준 위치에 곱할 값.
        /// </summary>
        public static bool Lengthen(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes,
            float forearm, float palm, float finger, float thumb, out Matrix4x4[] newBindposes, out float[] factor)
        {
            newBindposes = null; factor = null;
            if (vertices == null || weights == null || boneNames == null || bindposes == null || weights.Length != vertices.Length) return false;
            if (!FindForearm(boneNames, weights, out int fore, out int hand) || fore >= bindposes.Length || hand >= bindposes.Length) return false;
            int n = Mathf.Min(boneNames.Length, bindposes.Length);
            var joint = new Vector3[n];
            for (int b = 0; b < n; b++) joint[b] = JointPosition(bindposes[b]);
            float length = (joint[hand] - joint[fore]).magnitude;
            if (length < MinForearm || length > MaxForearm) return false;
            var d = new Vector3[n];
            factor = new float[boneNames.Length];
            for (int b = 0; b < factor.Length; b++) factor[b] = 1f;
            var next = new int[n];          // 마디가 끝나는 관절(다음 뼈), 없으면 -1
            var open = new bool[n];         // 끝 마디: 다음 관절 너머 살도 늘인다
            for (int b = 0; b < n; b++) next[b] = -1;
            factor[hand] = forearm;
            d[hand] = (forearm - 1f) * (joint[hand] - joint[fore]);
            next[fore] = hand;
            string prefix = boneNames[hand];
            int palmEnd = System.Array.IndexOf(boneNames, prefix + "Middle1");
            if (palmEnd >= 0 && palmEnd < n) next[hand] = palmEnd;
            foreach (var name in FingerNames)
            {
                int parent = hand;
                for (int j = 1; j <= 4; j++)
                {
                    int b = System.Array.IndexOf(boneNames, prefix + name + j);
                    if (b < 0 || b >= n) break;
                    float k = j == 1 ? palm : name == "Thumb" ? thumb : finger;
                    factor[b] = k;
                    d[b] = d[parent] + (k - 1f) * (joint[b] - joint[parent]);
                    if (j > 1) { next[parent] = b; open[parent] = j == 4; }
                    parent = b;
                }
            }
            // 뼈 b 에 붙은 살의 이동: 마디 시작 관절의 이동 d[b] 에서 끝 관절의 이동 d[next] 까지, 마디를 따라 고르게
            // (아래팔은 팔꿈치 0 → 손목 d[hand], 손바닥은 손목 → 가운데손가락 뿌리 방향)
            Vector3 Shift(int b, Vector3 v)
            {
                if (b < 0 || b >= n) return Vector3.zero;
                int c = next[b];
                if (c < 0) return d[b];
                var seg = joint[c] - joint[b];
                float sq = seg.sqrMagnitude;
                if (sq < 1e-10f) return d[b];
                float t = Vector3.Dot(v - joint[b], seg) / sq;
                t = open[b] ? Mathf.Max(0f, t) : Mathf.Clamp01(t);
                return d[b] + (d[c] - d[b]) * t;
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                var v = vertices[i];
                vertices[i] = v + Shift(w.boneIndex0, v) * w.weight0 + Shift(w.boneIndex1, v) * w.weight1
                                + Shift(w.boneIndex2, v) * w.weight2 + Shift(w.boneIndex3, v) * w.weight3;
            }
            newBindposes = (Matrix4x4[])bindposes.Clone();
            for (int b = 0; b < n; b++)
                if (d[b].sqrMagnitude > 0f) newBindposes[b] = bindposes[b] * Matrix4x4.Translate(-d[b]);
            return true;
        }

        static bool IsTorso(string name) =>
            !string.IsNullOrEmpty(name) && (name.Contains("Shoulder") || name.Contains("Spine") || name.Contains("Neck") || name.Contains("Head") || name.Contains("Hips"));

        /// <summary>
        /// 2026-11-29: 몸통 뼈(어깨 · 척추 · 목 · 머리 · 엉덩이)에 붙은 가중치를 이 팔의 위팔 뼈(…ForeArm 의 이름에서 Fore 를 뺀 것)로 옮긴다.
        /// 같은 정점에 위팔 가중치가 이미 있으면 거기에 더한다. 옮긴 정점 수를 돌려준다(위팔 · 아래팔을 못 찾으면 0).
        /// </summary>
        public static int RebindTorso(BoneWeight[] weights, string[] boneNames, BoneWeight[] forFind = null)
        {
            if (weights == null || boneNames == null) return 0;
            if (!FindForearm(boneNames, forFind ?? weights, out int fore, out _)) return 0;
            int upper = System.Array.IndexOf(boneNames, boneNames[fore].Replace("ForeArm", "Arm"));
            if (upper < 0) return 0;
            int moved = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                bool any = false;
                int Fix(int bone, float weight)
                {
                    if (weight <= 0f || bone < 0 || bone >= boneNames.Length || !IsTorso(boneNames[bone])) return bone;
                    any = true; return upper;
                }
                w.boneIndex0 = Fix(w.boneIndex0, w.weight0); w.boneIndex1 = Fix(w.boneIndex1, w.weight1);
                w.boneIndex2 = Fix(w.boneIndex2, w.weight2); w.boneIndex3 = Fix(w.boneIndex3, w.weight3);
                if (!any) continue;
                // 같은 뼈로 모인 가중치를 하나로 합친다(Unity 는 같은 뼈가 두 번 나와도 그리지만 정리해 둔다)
                weights[i] = Merge(w);
                moved++;
            }
            return moved;
        }

        /// <summary>
        /// 2026-11-29: 몸통 뼈 가중치의 합이 절반을 넘던 정점(잘린 어깨 끝)을 위팔 관절 쪽으로 keep 배만 남기고 당긴다(바인드 공간).
        /// weights 는 옮겨 붙이기 전 원래 가중치. 움직인 정점 수를 돌려준다.
        /// </summary>
        public static int CloseShoulder(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes, float keep)
        {
            if (vertices == null || weights == null || bindposes == null || weights.Length != vertices.Length) return 0;
            if (!FindForearm(boneNames, weights, out int fore, out _)) return 0;
            int upper = System.Array.IndexOf(boneNames, boneNames[fore].Replace("ForeArm", "Arm"));
            if (upper < 0 || upper >= bindposes.Length) return 0;
            var joint = JointPosition(bindposes[upper]);
            float Torso(int b, float w) => w > 0f && b >= 0 && b < boneNames.Length && IsTorso(boneNames[b]) ? w : 0f;
            int moved = 0;
            // 위팔 축(어깨 관절 → 팔꿈치): 그 축의 어깨 쪽 끝(길이의 15 % 안쪽과 그 너머)에 있는 살도 축으로 오므려 잘린 소매 끝을 닫는다
            var elbow = fore < bindposes.Length ? JointPosition(bindposes[fore]) : joint;
            var axis = elbow - joint; float len = axis.magnitude; if (len > 1e-5f) axis /= len;
            // 위팔 소매의 보통 굵기(축에서의 거리, 위팔 길이의 30~80 % 구간 중간값): 겨드랑이 · 어깨 쪽 살이 이보다 1.3배 넘게 튀어나오면 그만큼까지 당긴다
            // (바깥에서 본 사진의 들쭉날쭉한 어깨 끝 조각: 위팔에만 붙은 정점이 축에서 9.5 cm 넘게 떨어져 있었다)
            float typical = 0f;
            if (len > 1e-5f)
            {
                var radii = new System.Collections.Generic.List<float>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    var w = weights[i];
                    if (w.boneIndex0 != upper || w.weight0 < 0.8f) continue;
                    float along = Vector3.Dot(vertices[i] - joint, axis) / len;
                    if (along < 0.3f || along > 0.8f) continue;
                    radii.Add(Vector3.ProjectOnPlane(vertices[i] - joint, axis).magnitude);
                }
                if (radii.Count > 8) { radii.Sort(); typical = radii[radii.Count / 2]; }
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                if (typical > 0f && weights[i].boneIndex0 == upper && weights[i].weight0 >= 0.5f)
                {
                    float along = Vector3.Dot(vertices[i] - joint, axis) / len;
                    if (along < 0.6f)
                    {
                        var c = joint + axis * (along * len);
                        var radial = vertices[i] - c; float r = radial.magnitude, cap = typical * 1.3f;
                        if (r > cap) { vertices[i] = c + radial * (cap / r); moved++; }
                    }
                }
                if (len > 1e-5f)
                {
                    float along = Vector3.Dot(vertices[i] - joint, axis) / len;
                    if (along < 0.15f)
                    {
                        float u0 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, -0.05f, along));
                        var c = joint + axis * (Mathf.Max(along, -0.05f) * len);
                        var closed = c + (vertices[i] - c) * keep;
                        if (u0 > 0f) { vertices[i] = Vector3.Lerp(vertices[i], closed, u0); moved++; }
                    }
                }
                var w = weights[i];
                float t = Torso(w.boneIndex0, w.weight0) + Torso(w.boneIndex1, w.weight1) + Torso(w.boneIndex2, w.weight2) + Torso(w.boneIndex3, w.weight3);
                if (t <= 0.5f) continue;
                // 절반 → 1 사이에서 부드럽게 더 오므린다(경계에 턱이 생기지 않게)
                float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, t));
                vertices[i] = Vector3.Lerp(vertices[i], joint + (vertices[i] - joint) * keep, u);
                moved++;
            }
            return moved;
        }

        /// <summary>
        /// 2026-11-30: 아래팔(팔꿈치 → 손목) 45~90 % 구간에서 축에서 cap × (10~45 % 구간 중간 굵기)보다 먼 정점을 그 거리까지 당긴다(바인드 공간).
        /// 소매 끝단이 종처럼 벌어진 것을 오므린다. 손목 살(가는 곳)은 cap 안이라 움직이지 않는다. 움직인 정점 수를 돌려준다.
        /// </summary>
        public static int TightenCuff(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes, float cap)
        {
            if (vertices == null || weights == null || bindposes == null || weights.Length != vertices.Length || cap <= 0f) return 0;
            if (!FindForearm(boneNames, weights, out int fore, out int hand) || fore >= bindposes.Length || hand >= bindposes.Length) return 0;
            var elbow = JointPosition(bindposes[fore]); var axis = JointPosition(bindposes[hand]) - elbow;
            float len = axis.magnitude; if (len < 1e-5f) return 0; axis /= len;
            bool OnArm(BoneWeight w) => (w.boneIndex0 == fore || w.boneIndex0 == hand) && w.weight0 >= 0.5f;
            var radii = new System.Collections.Generic.List<float>();
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!OnArm(weights[i])) continue;
                float t = Vector3.Dot(vertices[i] - elbow, axis) / len;
                if (t >= 0.1f && t <= 0.45f) radii.Add(Vector3.ProjectOnPlane(vertices[i] - elbow, axis).magnitude);
            }
            if (radii.Count < 8) return 0;
            radii.Sort(); float limit = radii[radii.Count / 2] * cap;
            int moved = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!OnArm(weights[i])) continue;
                float t = Vector3.Dot(vertices[i] - elbow, axis) / len;
                // 45 → 55 % 에서 들어가고 85 → 92 % 에서 빠진다(경계에 턱이 생기지 않게)
                float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.55f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 0.92f, t)));
                if (u <= 0f) continue;
                var c = elbow + axis * (t * len); var radial = vertices[i] - c; float r = radial.magnitude;
                if (r <= limit) continue;
                vertices[i] = c + radial * Mathf.Lerp(1f, limit / r, u);
                moved++;
            }
            return moved;
        }

        static BoneWeight Merge(BoneWeight w)
        {
            var idx = new[] { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 };
            var val = new[] { w.weight0, w.weight1, w.weight2, w.weight3 };
            for (int a = 0; a < 4; a++)
                for (int b = a + 1; b < 4; b++)
                    if (val[a] > 0f && val[b] > 0f && idx[a] == idx[b]) { val[a] += val[b]; val[b] = 0f; idx[b] = 0; }
            // 큰 것부터
            System.Array.Sort(val, idx); System.Array.Reverse(val); System.Array.Reverse(idx);
            return new BoneWeight { boneIndex0 = idx[0], weight0 = val[0], boneIndex1 = idx[1], weight1 = val[1], boneIndex2 = idx[2], weight2 = val[2], boneIndex3 = idx[3], weight3 = val[3] };
        }

        static bool IsFinger(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.Contains("Hand")) return false;
            for (int f = 0; f < FingerNames.Length; f++) if (name.Contains(FingerNames[f])) return true;
            return false;
        }

        /// <summary>
        /// 2026-11-29: 손가락 마디를 그 마디 뼈(관절 → 다음 관절) 둘레로 굵힌다. 정점마다 가중치가 가장 큰 손가락 뼈의 축을 쓰고,
        /// 손가락 뼈 가중치의 합만큼만 굵힌다(손바닥과 만나는 곳은 덜). 길이는 그대로. 엄지 첫 뼈(손바닥 살 속)는 건드리지 않는다.
        /// 움직인 정점 수를 돌려준다.
        /// </summary>
        public static int ThickenFingers(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes, float scale, float thumbScale = float.NaN)
        {
            if (vertices == null || weights == null || boneNames == null || bindposes == null || weights.Length != vertices.Length) return 0;
            int n = Mathf.Min(boneNames.Length, bindposes.Length);
            var origin = new Vector3[n]; var axis = new Vector3[n]; var finger = new bool[n];
            for (int b = 0; b < n; b++)
            {
                string name = boneNames[b];
                if (!IsFinger(name) || name.Length == 0) continue;
                char digit = name[name.Length - 1];
                if (digit < '1' || digit > '3') continue;
                if (digit == '1' && name.Contains("Thumb")) continue;
                origin[b] = JointPosition(bindposes[b]);
                // 다음 관절(끝 마디는 앞 관절에서 온 방향)
                int next = digit < '3' ? System.Array.IndexOf(boneNames, name.Substring(0, name.Length - 1) + (char)(digit + 1)) : -1;
                int prev = digit > '1' ? System.Array.IndexOf(boneNames, name.Substring(0, name.Length - 1) + (char)(digit - 1)) : -1;
                Vector3 dir = next >= 0 && next < n ? JointPosition(bindposes[next]) - origin[b] : prev >= 0 && prev < n ? origin[b] - JointPosition(bindposes[prev]) : Vector3.zero;
                if (dir.sqrMagnitude < 1e-10f) continue;
                axis[b] = dir.normalized; finger[b] = true;
            }
            int moved = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                int best = -1; float bestWeight = 0f, sum = 0f;
                void Take(int bone, float weight)
                {
                    if (weight <= 0f || bone < 0 || bone >= n || !finger[bone]) return;
                    sum += weight;
                    if (weight > bestWeight) { bestWeight = weight; best = bone; }
                }
                Take(w.boneIndex0, w.weight0); Take(w.boneIndex1, w.weight1); Take(w.boneIndex2, w.weight2); Take(w.boneIndex3, w.weight3);
                if (best < 0) continue;
                var rel = vertices[i] - origin[best];
                var centre = origin[best] + axis[best] * Vector3.Dot(rel, axis[best]);
                float k = !float.IsNaN(thumbScale) && boneNames[best].Contains("Thumb") ? thumbScale : scale;
                vertices[i] = centre + (vertices[i] - centre) * Mathf.Lerp(1f, k, Mathf.Clamp01(sum));
                moved++;
            }
            return moved;
        }

        static int Bin(Vector3 radial, Vector3 side, Vector3 up, int bins)
        {
            float around = Mathf.Atan2(Vector3.Dot(radial, up), Vector3.Dot(radial, side)) / (2f * Mathf.PI) * bins;
            if (around < 0f) around += bins;
            return Mathf.Min(bins - 1, Mathf.FloorToInt(around));
        }

        /// <summary>
        /// 2026-11-29: 턱 자리(t solid~until)의 표시된 정점은 노멀을 뼈 축에서 바깥으로 곧게 둔다(from~solid 에서 서서히). 겹친 두 껍질
        /// (팔뚝 관의 끝 · 손목 살)의 노멀이 같아져 이은 자리에 그늘 줄이 생기지 않는다. normals 를 그 자리에서 고친다.
        /// </summary>
        public static void RadialNormals(Vector3[] normals, Vector3[] vertices, bool[] changed, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes,
            float from, float solid, float until)
        {
            if (normals == null || vertices == null || changed == null || normals.Length != vertices.Length) return;
            if (!FindForearm(boneNames, weights, out int forearm, out int hand) || forearm >= bindposes.Length || hand >= bindposes.Length) return;
            var elbow = JointPosition(bindposes[forearm]);
            var axis = JointPosition(bindposes[hand]) - elbow;
            float length = axis.magnitude;
            if (length < MinForearm || length > MaxForearm) return;
            axis /= length;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!changed[i]) continue;
                float along = Vector3.Dot(vertices[i] - elbow, axis), t = along / length;
                if (t <= from || t >= until) continue;
                var radial = vertices[i] - (elbow + axis * along);
                if (radial.sqrMagnitude < 1e-10f) continue;
                float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, solid, t));
                normals[i] = Vector3.Slerp(normals[i], radial.normalized, w).normalized;
            }
        }

        /// <summary>
        /// 2026-11-29: 표시된 정점의 노멀을 새 모양에서 다시 낸다. 원래 자리가 같은 정점(UV 솔기로 갈라진 것)은 한 점으로 보고
        /// 둘레 삼각형의 면 노멀(넓이 가중)을 더한다 — Mesh.RecalculateNormals 는 솔기마다 금이 간다. 표시 안 된 정점은 그대로.
        /// </summary>
        public static Vector3[] SmoothNormals(Vector3[] moved, Vector3[] original, int[] triangles, Vector3[] normals, bool[] changed)
        {
            var result = (Vector3[])normals.Clone();
            if (changed == null) return result;
            var group = new int[moved.Length];
            var first = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            for (int i = 0; i < original.Length; i++)
            {
                var key = Vector3Int.RoundToInt(original[i] * 100000f);
                if (!first.TryGetValue(key, out int g)) { g = i; first[key] = i; }
                group[i] = g;
            }
            var sum = new Vector3[moved.Length];
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                if (!changed[a] && !changed[b] && !changed[c]) continue;
                var face = Vector3.Cross(moved[b] - moved[a], moved[c] - moved[a]);   // 길이 = 넓이 x 2
                sum[group[a]] += face; sum[group[b]] += face; sum[group[c]] += face;
            }
            for (int i = 0; i < result.Length; i++)
                if (changed[i] && sum[group[i]].sqrMagnitude > 1e-16f) result[i] = sum[group[i]].normalized;
            return result;
        }

        /// <summary>Whole mesh. Returns null when the forearm/hand bones are not found or the units look wrong.</summary>
        public static Vector3[] Apply(Vector3[] vertices, BoneWeight[] weights, string[] boneNames, Matrix4x4[] bindposes,
            AnimationCurve pad, float gain, float skinFrom, float skinTo, out float maxDisplacement)
        {
            maxDisplacement = 0f;
            if (vertices == null || weights == null || bindposes == null || weights.Length != vertices.Length) return null;
            if (!FindForearm(boneNames, weights, out int forearm, out int hand) || forearm >= bindposes.Length || hand >= bindposes.Length) return null;
            var elbow = JointPosition(bindposes[forearm]);
            var wrist = JointPosition(bindposes[hand]);
            float length = Vector3.Distance(elbow, wrist);
            if (length < MinForearm || length > MaxForearm) return null;
            var result = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                result[i] = Pad(vertices[i], elbow, wrist, HandWeight(weights[i], boneNames), pad, gain, skinFrom, skinTo);
                maxDisplacement = Mathf.Max(maxDisplacement, (result[i] - vertices[i]).magnitude);
            }
            return result;
        }
    }
}
