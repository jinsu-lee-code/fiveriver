# 인민군 함성 교체 · 2026-12-01

- 지시: "함성소리가 사람 함성이 아닌거 같은느낌이라 … 다시 만지던지 찾든지 해봐".
- 예전 소리(11-29): 신경망 TTS 목소리 104벌을 외침처럼 비틀어 40여 겹 쌓은 것. 힘의 절반 이상이 500 Hz 아래, 잡음 성분이 거의 없는 매끈한 음(스펙트럼 평탄도 0.004)이라 웅웅거리는 기계 목소리처럼 들렸다.
- VARCO Sound 사운드 이펙트로 두 번 생성(각 50포인트, 후보 3개씩).
  - 1차 `r1_battle_cry_*`: 골짜기 · 메아리 · "hurrah" 프롬프트. 1 · 3번은 함성이 뚝뚝 끊김(사이 -60 dB), 2번은 작고 띄엄띄엄 → 안 씀.
  - 2차 `r2_soldier_charge_*`: 아래 프롬프트. 셋 다 끊김 없이 이어지고 힘이 730~780 Hz(남자가 목청껏 지르는 높이), 평탄도 0.03~0.04(거친 숨 · 목 소리), 튀는 잡음 없음.
- 채택: 2차 1번 → `SFX_KPA_Shout_Distant_01`(10.0초), 2차 2번 → `_02`(8.0초). `make_kpa_shout.py` 로 4.2 kHz 위를 부드럽게 깎고(공기 흡수), 0.42초 뒤 -13 dB 능선 메아리 한 번, 최대 -6 dB(예전과 같음 — SoundLibrary 음량 0.75 그대로).
- 확인: 에디터 플레이 모드 주 공세 — 0.9초 호루라기, 3.4초 새 함성(집결지 106 m, 3D), 대사 중에는 기존 규칙대로 줄어듦. 헤드폰으로는 아직 안 들음.
- 생성기는 "만세" 같은 낱말을 정확히 못 낸다 — 지금 함성은 말 없는 "와아" 함성이다. 낱말이 꼭 필요하면 녹음이나 VARCO 음성(한국어)으로 따로 얹어야 한다.
- 들어보기: `들어보기/` (0 = 게임에 넣은 것, 9 = 예전 TTS 합성).

2차 프롬프트(채택):

    Large crowd of army soldiers screaming and yelling as they charge uphill in a human wave attack, many hoarse male throats shouting at full strength, voices cracking, some individual yells stand out over the mass. Recorded outdoors from a few hundred meters away, open air, hill echo. Realistic, no music, no gunfire, no synth.
