using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 임무 2 · 3 그레이박스 위에 모델(FBX)을 입힌다. Mission2MapBuilder.BuildContent 끝에서 불린다.
    // 규칙: 그레이박스 물체 · 충돌체 · 연결은 그대로 두고 MeshRenderer 만 끈다. 모델은 그 아래 빈 물체 "Model" 의 자식(FBX 인스턴스)으로 넣는다.
    // "Model" 이 부모 스케일을 상쇄한다 (추가 yaw 는 90도 배수만 쓴다 — 그래야 기울어지지 않는다). 모델에는 충돌체가 없다.
    // 모델 파일이 없으면 경고 한 줄만 남기고 그레이박스를 켠 채로 둔다.
    public static class Mission2Dressing
    {
        public const string ModelName = "Model";
        const string Dir = "Assets/_Project/Art/Models/";
        const string LcvpBody = Dir + "Vehicles/LCVP/SM_VH_LCVP.fbx";
        const string LcvpRamp = Dir + "Vehicles/LCVP/SM_VH_LCVP_Ramp.fbx";
        const string Marine = Dir + "Characters/USMC_Marine/SM_CH_USMC_Marine_Static.fbx";
        const string Pow = Dir + "Characters/KPA_POW/SM_CH_KPA_POW_Static.fbx";
        const string Shophouse = Dir + "Buildings/Shophouse/SM_BD_Shophouse_Cement.fbx";
        const string Brick = Dir + "Buildings/BrickBuilding/SM_BD_BrickBuilding_2F.fbx";
        const string Church = Dir + "Buildings/Church/SM_BD_Church_Brick.fbx";
        const string CityHall = Dir + "Buildings/CityHall/SM_BD_CityHall.fbx";
        const string Hangar = Dir + "Buildings/Hangar/SM_BD_Hangar.fbx";
        const string Tochka = Dir + "Props/Tochka/SM_PR_Tochka.fbx";
        const string Zis3 = Dir + "Vehicles/ZiS3/SM_VH_ZiS3_Abandoned.fbx";
        const string Sherman = Dir + "Vehicles/M4A3E8/SM_VH_M4A3E8.fbx";
        const string T34 = Dir + "Vehicles/T34_85_V5/SM_VH_T34_85_V5.fbx";
        const string T34Mat = Dir + "Vehicles/T34_85_V5/M_VH_T34_V5.mat";
        const string Wall = Dir + "Props/FortressWall/SM_PR_FortressWall.fbx";
        const string Rubble = Dir + "Props/StoneRubble/SM_PR_StoneRubble.fbx";
        const string Truck = Dir + "Vehicles/GMC_Wreck/SM_VH_GMC_Truck_Wreck.fbx";
        const string Wire = Dir + "Props/BarbedWire/SM_PR_BarbedWireFence.fbx";
        const string Stake = Dir + "Props/MineStake/SM_PR_MineStake.fbx";
        const string Sandbag = Dir + "Props/Sandbag/SM_PR_SandbagWall.fbx";

        // 확인 도구가 "없는 모델 파일" 을 셀 때 쓴다
        public static readonly string[] ModelPaths =
        {
            LcvpBody, LcvpRamp, Marine, Pow, Shophouse, Brick, Church, CityHall, Hangar, Tochka, Zis3, Sherman, T34,
            Wall, Rubble, Truck, Wire, Stake, Sandbag,
        };

        // ---- 상륙정 (블렌더에서 잰 값으로 고친다) ----
        // 갑판 윗면 높이 (몸체 모델 원점에서 위로 m). 블렌더에서 위에서 광선을 쏴 잼(2026-12-07): 바닥이 앞 0.36 → 뒤 0.75 로 비스듬해 가운데 값 0.5.
        // 갑판이 그레이박스 Floor 윗면(= 경첩 높이, SeaLevel+0.3)에 오도록 몸체를 내린다 (0.7 이면 앞쪽 바닥이 수면 아래로 들어갔다)
        public const float LcvpDeck = 0.5f;
        // 몸체 원점에서 램프 경첩(램프 아래 뒤 모서리)까지 앞으로 m (블렌더에서 램프 조각을 떼어 잼). 램프 FBX 원점이 이 경첩이고 높이는 몸체 바닥(0)
        const float LcvpHingeZ = 3.735f;   // 블렌더 출력값 (경첩 = 램프 안쪽 기운 면이 갑판 높이 0.5 와 만나는 선)

        const float MarineHeight = 1.75f;
        // 셔먼: 포신을 편 뒤 경계 가운데가 앞으로 간 양 (블렌더 출력 shermanShift). 차체가 뒤로 밀리지 않게 그만큼 앞으로
        const float ShermanShift = 0.13f;
        // 적 전차: 높이를 실물 2.7 m 로 고르게 (긴 변 8.1 에 맞추면 높이 3.15 가 됐다 — 모델 포신이 짧아 긴 변이 차체 길이에 가깝다).
        // 포신은 모델 +Z 끝에 있음을 블렌더에서 확인(2026-12-07) → T34Yaw 0
        const float T34Height = 2.7f, T34Yaw = 0f;
        // 집: 폭 · 깊이는 그레이박스(10 x 10)에 축별로 맞추고, 높이 배율은 폭 배율의 이 범위 안으로 묶는다 (정면 비율이 깨지지 않게)
        const float HouseMinStretch = 0.75f, HouseMaxStretch = 1.35f;
        // 교회 종: 모델 정면 끝에서 안쪽으로 · 모델 바닥에서 위로 (모델 경계 상자 기준 추정)
        const float ChurchBellInset = 1.5f, ChurchBellHeight = 13f;

        // 맞춤 방식. target 은 모델 축 기준 (X 폭, Y 높이, Z 깊이)
        enum Fit
        {
            None,      // 크기 그대로
            Axes,      // 축별로 그레이박스 크기에
            Height,    // 높이에 맞춰 고르게
            Longest,   // 긴 수평 변을 target.z 에 맞춰 고르게
            Fence,     // X · Y 는 축별, Z 는 Y 배율 (철조망: 두께를 0.1 로 누르지 않는다)
            House,     // X · Z 는 축별, Y 는 범위 안에서
        }

        enum Anchor
        {
            Pivot,    // 모델 원점을 자리에
            Bounds,   // 모델 경계 상자의 바닥 가운데를 자리에
        }

        const StaticEditorFlags Moving = 0;

        static Transform[] all;   // 입히기 전 물체 목록 (새로 넣는 Model 은 들어가지 않는다)
        static Terrain terrain;
        static readonly HashSet<string> warned = new();
        static int placed, capped;

        public static void Apply(Transform root, Terrain ground, bool incheon)
        {
            if (root == null) return;
            all = root.GetComponentsInChildren<Transform>(true);
            terrain = ground;
            warned.Clear();
            placed = capped = 0;
            try
            {
                if (incheon) DressIncheon();
                else DressNorth();
            }
            catch (System.Exception e)
            {
                // 모델 입히기가 실패해도 그레이박스 씬은 저장되게 한다
                Debug.LogException(e);
            }
            finally
            {
                Debug.Log($"[M2] 모델 교체 {placed}곳 ({root.name}), 높이 배율을 묶은 집 {capped}채, 없는 모델 파일 {warned.Count}개");
                all = null;
                terrain = null;
            }
        }

        // ---- 인천 ----
        static void DressIncheon()
        {
            var boat = Find("LCVP");
            if (boat != null)
            {
                var hinge = boat.Find("RampHinge");
                var h = hinge != null ? boat.InverseTransformPoint(hinge.position) : new Vector3(0f, 0.3f, 4.5f);
                var at = boat.TransformPoint(new Vector3(0f, h.y - LcvpDeck, h.z - LcvpHingeZ));
                if (Place(boat, LcvpBody, at, boat.rotation, Vector3.zero, Fit.None, Anchor.Pivot, Moving) != null)
                {
                    foreach (string part in new[] { "Floor", "Side_W", "Side_E", "Back" }) Hide(boat.Find(part));
                    // 램프 파일이 없으면 몸체만 두고 그레이박스 Ramp 를 켜 둔다
                    if (hinge != null && Place(hinge, LcvpRamp, hinge.position, hinge.rotation, Vector3.zero, Fit.None, Anchor.Pivot, Moving) != null)
                        Hide(hinge.Find("Ramp"));
                }
            }
            foreach (var p in Named("Marine_")) SwapPerson(p, Marine, Fit.Height);
            // 길(x 4900) 서쪽 집은 정면이 동쪽(yaw 90), 동쪽 집은 서쪽(yaw -90). 두 모델을 번갈아, 동쪽은 반대로
            foreach (var t in Named("IncheonHouse_W_")) SwapBox(t, Index(t) % 2 == 0 ? Shophouse : Brick, 90f, Fit.House, true);
            foreach (var t in Named("IncheonHouse_E_")) SwapBox(t, Index(t) % 2 == 0 ? Brick : Shophouse, -90f, Fit.House, true);
            foreach (var t in Named("LadderTopRubble_")) SwapBox(t, Rubble, 0f, Fit.Axes);
            foreach (var t in Named("Sandbags_")) SwapBox(t, Sandbag, 0f, Fit.Axes);
        }

        // ---- 북진 ----
        static void DressNorth()
        {
            // 가산
            foreach (var t in Named("Wall_")) SwapBox(t, Wall, 0f, Fit.Axes);
            foreach (var t in Named("BrokenWall_")) SwapBox(t, Wall, 0f, Fit.Axes);
            foreach (var t in Named("Rubble_").Concat(Named("GapRubble_"))) SwapBox(t, Rubble, 0f, Fit.Axes);

            // 길
            SwapBox(Find("AbandonedTruck"), Truck, 0f, Fit.Axes);
            var gun = Find("AbandonedGun");
            if (gun != null)
            {
                // 충돌체 가운데(바닥)에 모델 경계 가운데를 맞춘다. 포구는 남쪽(yaw 180)
                var col = gun.GetComponent<BoxCollider>();
                var foot = col != null ? col.center - Vector3.up * (col.size.y * 0.5f) : Vector3.zero;
                SwapRooted(gun, Zis3, foot, 180f, Fit.None, Vector3.zero, true);
            }
            foreach (var p in Named("POW_")) SwapPerson(p, Pow, Fit.None);

            // 임진강
            foreach (var t in Exact("Wire")) SwapBox(t, Wire, 0f, Fit.Fence);
            foreach (var t in Named("Tochka_"))
                if (SwapBox(t, Tochka, 180f, Fit.Axes) != null) Hide(Find("TochkaSlit_" + Index(t)));
            // 참호 흙둑: 모래주머니 벽 둘을 X 로 이어 하나의 Model 로
            foreach (var t in Named("TrenchBerm_")) SwapBox(t, Sandbag, 0f, Fit.Axes, false, 2);

            // 전차 길 (움직이는 물체 — 정적 아님)
            SwapRooted(Find("US_Tank"), Sherman, new Vector3(0f, 0f, ShermanShift), 0f, Fit.None, Vector3.zero, false);
            Paint(SwapRooted(Find("Enemy_Tank"), T34, Vector3.zero, T34Yaw, Fit.Height, new Vector3(0f, T34Height, 0f), false), T34Mat);

            // 지뢰 길
            foreach (var t in Exact("Stake")) SwapBox(t, Stake, 0f, Fit.Height);

            // 비행장: 격납고는 그레이박스 다섯 조각 대신 모델 하나 (Airfield/HangarModel/Model)
            var roof = Find("Hangar_Roof");
            if (roof != null)
            {
                var holder = new GameObject("HangarModel").transform;
                holder.SetParent(roof.parent, false);
                var at = roof.position;
                at.y = terrain != null ? GroundY(at) : at.y - 10.2f;
                holder.position = at;
                var flags = GameObjectUtility.GetStaticEditorFlags(roof.gameObject);
                GameObjectUtility.SetStaticEditorFlags(holder.gameObject, flags);
                if (Place(holder, Hangar, at, Quaternion.Euler(0f, 180f, 0f), Vector3.zero, Fit.None, Anchor.Bounds, flags) != null)
                    foreach (var t in Named("Hangar_")) Hide(t);
                else
                    Object.DestroyImmediate(holder.gameObject);
            }
            foreach (var t in Named("Sandbags_")) SwapBox(t, Sandbag, 0f, Fit.Axes);

            // 평양
            foreach (var t in Named("House_W_")) SwapBox(t, Index(t) % 2 == 0 ? Brick : Shophouse, 90f, Fit.House, true);
            foreach (var t in Named("House_E_")) SwapBox(t, Index(t) % 2 == 0 ? Shophouse : Brick, -90f, Fit.House, true);
            // 교회: 종탑 쪽 정면을 남쪽으로(180) — 모델 바닥 10.75 x 16 이 충돌체 12 x 16 과 겹치고 종탑이 그레이박스 종탑 자리에 온다
            var church = SwapBox(Find("Church"), Church, 180f, Fit.None, true);
            if (church != null)
            {
                Hide(Find("BellTower"));
                var bell = Find("Bell");
                if (bell != null && TryBounds(church, church.worldToLocalMatrix, out var b))
                {
                    float up = Mathf.Min(ChurchBellHeight, b.size.y - 0.5f);
                    bell.position = church.TransformPoint(new Vector3(b.center.x, b.min.y + up, b.max.z - ChurchBellInset));
                }
            }
            SwapBox(Find("CityHall"), CityHall, 180f, Fit.None, true);
        }

        // ---- 교체 도구 ----

        // 상자 그레이박스(Box/Solid/Part 의 Cube — localScale 이 크기) 하나를 모델로. 모델 경계의 바닥 가운데를 상자 바닥 가운데에 맞춘다.
        // onGround: 바닥을 지형 높이로 올린다 (건물 — 묻힌 0.2 m 만큼 문턱이 땅속에 들어가지 않게)
        static Transform SwapBox(Transform gray, string path, float yaw, Fit fit, bool onGround = false, int tile = 1)
        {
            if (gray == null) return null;
            var size = gray.lossyScale;
            var bottom = gray.TransformPoint(new Vector3(0f, -0.5f, 0f));
            float height = size.y;
            if (onGround && terrain != null)
            {
                float y = GroundY(bottom);
                if (y > bottom.y && y < bottom.y + height)
                {
                    height -= y - bottom.y;
                    bottom.y = y;
                }
            }
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var target = new Vector3(Stretch(size, turn * Vector3.right), height, Stretch(size, turn * Vector3.forward));
            var flags = GameObjectUtility.GetStaticEditorFlags(gray.gameObject);
            var model = Place(gray, path, bottom, gray.rotation * turn, target, fit, Anchor.Bounds, flags, tile);
            if (model != null) Hide(gray);
            // 높이 배율이 묶인 집: 그레이박스(충돌체) 윗면을 모델 꼭대기에 맞춘다. 바닥과 모델은 그대로
            if (model != null && fit == Fit.House && TryBounds(model, Matrix4x4.identity, out var mb))
            {
                float low = gray.TransformPoint(new Vector3(0f, 0.5f, 0f)).y - size.y, r = (mb.max.y - low) / size.y;
                if (Mathf.Abs(r - 1f) > 0.005f)
                {
                    var keep = model.position;
                    var gs = gray.localScale; gs.y *= r; gray.localScale = gs;
                    gray.position += Vector3.up * (size.y * (r - 1f) * 0.5f);
                    var ms = model.localScale; ms.y /= r; model.localScale = ms;
                    model.position = keep;
                }
            }
            return model;
        }

        // 뿌리(스케일 1, 충돌체 있음) 아래 여러 조각으로 된 그레이박스(전차 · 야포)를 모델 하나로. foot = 뿌리 로컬의 바닥 가운데
        static Transform SwapRooted(Transform rootT, string path, Vector3 foot, float yaw, Fit fit, Vector3 target, bool isStatic)
        {
            if (rootT == null) return null;
            var flags = isStatic ? FlagsOf(rootT) : Moving;
            var model = Place(rootT, path, rootT.TransformPoint(foot), rootT.rotation * Quaternion.Euler(0f, yaw, 0f), target, fit, Anchor.Bounds, flags);
            if (model != null) HideChildren(rootT);
            return model;
        }

        // 사람: 뿌리(발 자리, 스케일 1) 아래에 모델 원점을 그대로. Body 캡슐 렌더러만 끈다
        static void SwapPerson(Transform person, string path, Fit fit)
        {
            var model = Place(person, path, person.position, person.rotation, new Vector3(0f, MarineHeight, 0f), fit, Anchor.Pivot, Moving);
            if (model != null) HideChildren(person);
        }

        // parent 아래에 빈 물체 "Model" 을 만들고 그 안에 FBX 를 넣는다 (FBX 뿌리의 임포트 회전 · 스케일은 건드리지 않는다).
        // point = 기준점(Anchor)이 올 월드 자리, rotation = 모델의 월드 방향, target = 모델 축 기준 목표 크기. 실패하면 null
        static Transform Place(Transform parent, string path, Vector3 point, Quaternion rotation, Vector3 target, Fit fit, Anchor anchor, StaticEditorFlags flags, int tile = 1)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
            {
                if (warned.Add(path)) Debug.LogWarning("[M2] 모델 없음 — 그레이박스를 그대로 둔다: " + path);
                return null;
            }
            var wrap = new GameObject(ModelName).transform;
            wrap.SetParent(parent, false);
            float step = 0f;
            for (int i = 0; i < tile; i++)
            {
                var inst = PrefabUtility.InstantiatePrefab(asset, wrap) as GameObject;
                if (inst == null)
                {
                    Debug.LogWarning("[M2] 모델을 씬에 넣지 못함: " + path);
                    Object.DestroyImmediate(wrap.gameObject);
                    return null;
                }
                if (i > 0) inst.transform.localPosition += Vector3.right * (step * i);   // X 로 이어 붙인다
                else if (tile > 1 && TryBounds(wrap, wrap.worldToLocalMatrix, out var one)) step = one.size.x;
            }
            if (!TryBounds(wrap, wrap.worldToLocalMatrix, out var b))
            {
                if (warned.Add(path)) Debug.LogWarning("[M2] 모델에 렌더러가 없음 — 그레이박스를 그대로 둔다: " + path);
                Object.DestroyImmediate(wrap.gameObject);
                return null;
            }

            var s = Vector3.Max(b.size, Vector3.one * 0.001f);
            Vector3 k;
            switch (fit)
            {
                case Fit.Axes:
                    k = new Vector3(target.x / s.x, target.y / s.y, target.z / s.z);
                    break;
                case Fit.Height:
                    k = Vector3.one * (target.y / s.y);
                    break;
                case Fit.Longest:
                    k = Vector3.one * (target.z / Mathf.Max(s.x, s.z));
                    break;
                case Fit.Fence:
                {
                    float ky = target.y / s.y;
                    k = new Vector3(target.x / s.x, ky, ky);
                    break;
                }
                case Fit.House:
                {
                    float kx = target.x / s.x, ky = target.y / s.y;
                    float clamped = Mathf.Clamp(ky, kx * HouseMinStretch, kx * HouseMaxStretch);
                    if (!Mathf.Approximately(clamped, ky)) capped++;
                    k = new Vector3(kx, clamped, target.z / s.z);
                    break;
                }
                default:
                    k = Vector3.one;
                    break;
            }

            // 부모 스케일 상쇄: 모델 축마다 부모가 그 방향으로 늘이는 양으로 나눈다 (부모 기준 회전이 90도 배수일 때 정확)
            var local = Quaternion.Inverse(parent.rotation) * rotation;
            var ps = parent.lossyScale;
            wrap.localRotation = local;
            wrap.localScale = new Vector3(
                k.x / Stretch(ps, local * Vector3.right),
                k.y / Stretch(ps, local * Vector3.up),
                k.z / Stretch(ps, local * Vector3.forward));
            var a = anchor == Anchor.Bounds ? new Vector3(b.center.x, b.min.y, b.center.z) : Vector3.zero;
            wrap.position = point - rotation * Vector3.Scale(k, a);

            foreach (var t in wrap.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            // FBX 에 충돌체는 없어야 한다. 있으면 굽기 · 총알에 걸리지 않게 끈다
            var extra = wrap.GetComponentsInChildren<Collider>(true);
            if (extra.Length > 0)
            {
                foreach (var c in extra) c.enabled = false;
                if (warned.Add(path + "#collider")) Debug.LogWarning("[M2] 모델에 충돌체가 있어 껐다: " + path);
            }
            placed++;
            return wrap;
        }

        // ---- 작은 도구 ----
        static Transform Find(string name) => all.FirstOrDefault(t => t != null && t.name == name);
        static List<Transform> Exact(string name) => all.Where(t => t != null && t.name == name).ToList();
        static List<Transform> Named(string prefix) => all.Where(t => t != null && t.name.StartsWith(prefix, System.StringComparison.Ordinal)).ToList();

        // 이름 끝 번호 ("House_W_3" → 3, "Tochka_1" → 1)
        static int Index(Transform t)
        {
            string n = t.name;
            int.TryParse(n.Substring(n.LastIndexOf('_') + 1), out int i);
            return i;
        }

        static float GroundY(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

        // scale 로 늘인 공간에서 방향 dir(길이 1)이 늘어나는 양
        static float Stretch(Vector3 scale, Vector3 dir) => Mathf.Max(Vector3.Scale(scale, dir).magnitude, 0.0001f);

        // 재질을 가져오지 않는 FBX 에 따로 있는 재질을 모든 렌더러 · 모든 슬롯에 입힌다. 재질 파일이 없으면 경고만
        static void Paint(Transform model, string matPath)
        {
            if (model == null) return;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Debug.LogWarning("[M2] 재질 없음 — 기본 재질로 둔다: " + matPath);
                return;
            }
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(mat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);   // 프리팹 인스턴스 수정이 씬 저장에 남게
            }
        }

        static void Hide(Transform t)
        {
            if (t != null && t.TryGetComponent(out MeshRenderer r)) r.enabled = false;
        }

        // 뿌리 아래 그레이박스 렌더러를 모두 끈다 (Model 아래는 빼고)
        static void HideChildren(Transform rootT)
        {
            foreach (var r in rootT.GetComponentsInChildren<MeshRenderer>(true))
                if (!UnderModel(r.transform, rootT)) r.enabled = false;
        }

        // 뿌리 아래 첫 그레이박스 조각의 정적 플래그 (뿌리는 빈 물체라 조각에서 가져온다)
        static StaticEditorFlags FlagsOf(Transform rootT)
        {
            foreach (var r in rootT.GetComponentsInChildren<MeshRenderer>(true))
                if (!UnderModel(r.transform, rootT)) return GameObjectUtility.GetStaticEditorFlags(r.gameObject);
            return GameObjectUtility.GetStaticEditorFlags(rootT.gameObject);
        }

        // t 에서 stop(빼고)까지 올라가며 "Model" 이 있는가. stop 이 null 이면 씬 뿌리까지
        public static bool UnderModel(Transform t, Transform stop)
        {
            for (; t != null && t != stop; t = t.parent)
                if (t.name == ModelName) return true;
            return false;
        }

        // under 아래 모든 렌더러의 경계를 toSpace 공간에서 잰다 (메시 경계의 여덟 꼭짓점을 옮겨 감싼다 — 꺼진 물체도 잴 수 있다)
        public static bool TryBounds(Transform under, Matrix4x4 toSpace, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in under.GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                        Encapsulate(ref bounds, ref any, mf.sharedMesh.bounds, toSpace * r.transform.localToWorldMatrix);
                }
                else if (r is SkinnedMeshRenderer skin)
                {
                    var bone = skin.rootBone != null ? skin.rootBone : skin.transform;
                    Encapsulate(ref bounds, ref any, skin.localBounds, toSpace * bone.localToWorldMatrix);
                }
            }
            return any;
        }

        public static void Encapsulate(ref Bounds bounds, ref bool any, Bounds local, Matrix4x4 m)
        {
            Vector3 c = local.center, e = local.extents;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                if (any) bounds.Encapsulate(p);
                else
                {
                    bounds = new Bounds(p, Vector3.zero);
                    any = true;
                }
            }
        }
    }
}
