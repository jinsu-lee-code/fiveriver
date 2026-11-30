using FiveRivers.Core;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"):
    // 글 없이 슬픔을 잇는 물건 하나 — 어머니께 보내는 편지.
    //  재정비: 접힌 흰 편지가 그의 왼쪽 가슴 주머니에 꽂혀 있다(그가 "편지에 제 얘기도 한 줄" 하며 말을 건넬 때 보인다).
    //  전사: 맞고 넘어갈 때 주머니에서 빠져 팔랑이며 참호 바닥, 그의 손 옆에 내려앉는다(두 번째 컷 앞에 걸린다).
    //  그 뒤: 바닥에 남은 편지에 다가가면 플레이어가 줍는다. 결과 화면의 "어머니께 … 만수 올림" 이 그 편지다.
    // 모델 없이 얇은 상자 두 장(접힌 종이)으로 만든다. 매 프레임 할당 없음.
    public sealed class MansuLetter : MonoBehaviour
    {
        public enum State { Pocket, Falling, Lying, Taken }

        // 접힌 편지 크기 (m)
        public static Vector3 Size = new Vector3(0.15f, 0.004f, 0.10f);   // 2026-11-29: 9.5×6.5 cm 는 두 번째 컷에서 흰 점으로만 보였다 — 한 번 접은 편지 크기
        public static float FallSeconds = 1.5f, PickReach = 1.7f;
        // 가슴 주머니 자리: 그의 몸 기준(오른쪽 x · 위 y · 앞 z), 가슴뼈에서
        public static Vector3 PocketOffset = new Vector3(-0.085f, -0.02f, 0.115f);
        public static readonly Color Paper = new Color(0.92f, 0.89f, 0.80f);

        public State Now { get; private set; } = State.Pocket;
        public Vector3 RestPoint { get; private set; }

        Transform chest;
        Vector3 fallFrom, fallTo;
        Quaternion fallFromRot, fallToRot;
        float fallT;
        static Material paperMaterial;

        // 그의 가슴에 편지를 꽂는다. 이미 있으면 그것을 돌려준다.
        public static MansuLetter Attach(Transform man)
        {
            if (man == null) return null;
            var animator = man.GetComponentInChildren<Animator>();
            var chest = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
            if (chest == null) return null;
            var existing = chest.GetComponentInChildren<MansuLetter>(true);
            if (existing != null) return existing;
            var go = Build();
            var letter = go.AddComponent<MansuLetter>();
            letter.chest = chest;
            letter.ToPocket();
            return letter;
        }

        static GameObject Build()
        {
            var root = new GameObject("MansuLetter");
            if (paperMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                paperMaterial = new Material(shader != null ? shader : Shader.Find("Standard")) { name = "M_MansuLetter_Paper" };
                paperMaterial.color = Paper;
                if (paperMaterial.HasProperty("_Smoothness")) paperMaterial.SetFloat("_Smoothness", 0.12f);
            }
            // 두 겹: 접힌 면이 조금 벌어져 있다 (한 장짜리 판으로 안 보이게)
            for (int i = 0; i < 2; i++)
            {
                var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leaf.name = i == 0 ? "Leaf" : "Fold";
                Object.Destroy(leaf.GetComponent<Collider>());
                leaf.transform.SetParent(root.transform, false);
                leaf.transform.localScale = new Vector3(Size.x, Size.y * 0.5f, Size.z * (i == 0 ? 1f : 0.97f));
                leaf.transform.localPosition = new Vector3(0f, i * Size.y * 0.6f, i * 0.002f);
                leaf.transform.localRotation = Quaternion.Euler(i * -4f, 0f, 0f);
                var r = leaf.GetComponent<MeshRenderer>();
                r.sharedMaterial = paperMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return root;
        }

        void ToPocket()
        {
            var man = chest.root;
            transform.SetParent(chest, false);
            // 뼈에는 FBX 단위 배율(약 100)이 걸려 있다: 그대로 붙이면 9.5 cm 편지가 9.5 m 판이 되어 참호를 덮었다(2026-11-29 화면 확인)
            var ls = chest.lossyScale;
            transform.localScale = new Vector3(1f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            // 몸의 방향(뿌리)으로 자리를 잡고 가슴뼈에 붙인다: 주머니에서 위로 반쯤 나와 있고, 몸에 붙어 선다
            var body = Quaternion.LookRotation(Flat(man.forward), Vector3.up);
            transform.position = chest.position + body * PocketOffset;
            transform.rotation = body * Quaternion.Euler(-80f, 8f, 0f);
            Now = State.Pocket;
        }

        // 맞는 순간 부른다: 주머니에서 빠져 to 에 내려앉는다
        public void Drop(Vector3 to, Vector3 lookFrom)
        {
            if (Now != State.Pocket) return;
            transform.SetParent(null, true);
            transform.localScale = Vector3.one;
            fallFrom = transform.position;
            fallFromRot = transform.rotation;
            fallTo = to + Vector3.up * (Size.y * 0.5f + 0.003f);
            // 바닥에 누워, 글씨 면이 카메라 쪽을 본다(살짝 비스듬히)
            var across = Flat(lookFrom - to);
            fallToRot = Quaternion.LookRotation(across, Vector3.up) * Quaternion.Euler(0f, 25f, 0f);
            fallT = 0f;
            RestPoint = to;
            Now = State.Falling;
        }

        void Update()
        {
            if (Now != State.Falling) return;
            fallT += Time.deltaTime / Mathf.Max(0.05f, FallSeconds);
            float u = Mathf.Clamp01(fallT);
            transform.SetPositionAndRotation(FallPosition(fallFrom, fallTo, u, transform.position), FallRotation(fallFromRot, fallToRot, u));
            if (u >= 1f) Now = State.Lying;
        }

        // ---- 순수 계산 (테스트) ----
        // 종이는 곧게 떨어지지 않는다: 처음엔 몸을 따라 빨리, 그다음 좌우로 두 번 흔들리며 천천히 내려앉는다
        public static Vector3 FallPosition(Vector3 from, Vector3 to, float u, Vector3 _)
        {
            u = Mathf.Clamp01(u);
            float drop = 1f - (1f - u) * (1f - u);                          // 처음엔 빠르고 끝은 느리게
            var p = Vector3.Lerp(from, to, drop);
            float sway = Mathf.Sin(u * Mathf.PI * 4f) * 0.06f * (1f - u);  // 두 번 흔들리고 잦아든다
            var side = Vector3.Cross(Vector3.up, Flat(to - from));
            return p + side * sway;
        }

        public static Quaternion FallRotation(Quaternion from, Quaternion to, float u)
        {
            u = Mathf.Clamp01(u);
            var flutter = Quaternion.Euler(Mathf.Sin(u * Mathf.PI * 4f) * 28f * (1f - u), 0f, Mathf.Sin(u * Mathf.PI * 3f) * 20f * (1f - u));
            return Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, u)) * flutter;
        }

        // 쓰러진 사람 옆, 카메라 쪽으로 near m 떨어진 바닥: 두 번째 컷 앞에 편지가 걸린다
        public static Vector3 LandingPoint(Vector3 body, Vector3 camera, float near)
        {
            var dir = Flat(camera - body);
            return body + dir * near;
        }

        public bool InReach(Vector3 player) => Now == State.Lying && Flat2D(player - RestPoint) <= PickReach;

        public void Take()
        {
            if (Now != State.Lying && Now != State.Falling) return;
            Now = State.Taken;
            gameObject.SetActive(false);
        }

        // 회차를 다시 시작할 때: 주머니로 돌아간다
        public void Restore()
        {
            if (chest == null) { Destroy(gameObject); return; }
            gameObject.SetActive(true);
            ToPocket();
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        static float Flat2D(Vector3 v) { v.y = 0f; return v.magnitude; }
    }
}
