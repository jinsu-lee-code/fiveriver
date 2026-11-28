using System;
using System.Collections.Generic;
using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 탄약 상자 가까이에서 F: M1 예비탄을 가득 채우고, 바주카를 받았으면 로켓도 채운다.
    // 2026-11-29 (사용자 지시 "아무 곳에서 탄약상자에서 탄약 장전 가능하게 하고"): 구간 · 특정 상자 · 횟수 제한 없이,
    // 맵에 있는 모든 AmmoCrate 에서 보충된다. 상자 목록을 시작 때 한 번만 모으던 것을 주기적으로 다시 모아,
    // 나중에 켜지거나 생긴 상자(구간 전환으로 켜진 맵 조각 등)도 빠짐없이 쓴다.
    [DefaultExecutionOrder(20)]
    public sealed class Resupplier : MonoBehaviour
    {
        // 상자 목록을 다시 모으는 간격(초). 상자 수가 적어 부담이 없다.
        public const float RescanInterval = 1f;

        [SerializeField] WeaponConfig config;
        [SerializeField] PlayerController player;
        [SerializeField] WeaponHolder weapons;

        AmmoCrate[] crates = Array.Empty<AmmoCrate>();
        float nextScanAt;
        readonly List<AmmoCrate> usable = new List<AmmoCrate>();
        readonly List<Vector3> usablePositions = new List<Vector3>();

        public AmmoCrate Nearby { get; private set; }
        public event Action Resupplied;

        void Start()
        {
            Rescan();
        }

        void Rescan()
        {
            crates = FindObjectsByType<AmmoCrate>(FindObjectsSortMode.None);
            nextScanAt = Time.unscaledTime + RescanInterval;
        }

        // 가장 가까운 상자의 번호(범위 안). 없으면 -1. 모든 상자에 같은 거리 규칙을 쓴다.
        public static int NearestWithin(IReadOnlyList<Vector3> positions, Vector3 from, float range)
        {
            int found = -1;
            float best = range;
            for (int i = 0; i < positions.Count; i++)
            {
                float d = Vector3.Distance(from, positions[i]);
                if (d <= best)
                {
                    best = d;
                    found = i;
                }
            }
            return found;
        }

        void Update()
        {
            if (Time.unscaledTime >= nextScanAt) Rescan();

            // 2026-11-29 (사용자 지시 "테스트가 실제 경로를 검사하지 않음"): 같은 반복문을 따로 돌리지 않고 NearestWithin 을 쓴다 (동작 동일).
            usable.Clear();
            usablePositions.Clear();
            foreach (var crate in crates)
            {
                if (crate == null || !crate.isActiveAndEnabled) continue;
                usable.Add(crate);
                usablePositions.Add(crate.transform.position);
            }
            int index = NearestWithin(usablePositions, transform.position, config.resupplyDistance);
            Nearby = index >= 0 ? usable[index] : null;

            if (Nearby != null && player.Gate.CanAct && !weapons.Switching && player.Controls.Resupply.WasPressedThisFrame())
            {
                weapons.M1.Magazine.Refill();
                if (weapons.BazookaUnlocked) weapons.Bazooka.Refill();
                Resupplied?.Invoke();
            }
        }
    }
}
