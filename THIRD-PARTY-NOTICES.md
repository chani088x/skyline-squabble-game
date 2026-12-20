# 서드파티 고지

이 게임에 포함된 외부 에셋과 라이브러리.

## 효과음

Kenney (www.kenney.nl)의 효과음 팩. 라이선스는 Creative Commons Zero (CC0, https://creativecommons.org/publicdomain/zero/1.0/)로, 상업적 이용이 가능하고 출처 표기는 선택 사항이다. 각 팩의 원본 라이선스 파일은 `Assets/ThirdParty/Kenney/<팩>/License.txt`에 있다.

| 팩 | 쓰는 곳 | 포함한 파일 수 | 받은 곳 | 받은 날 |
|---|---|---|---|---|
| Impact Sounds 1.0 | 붕괴, 피격, 때리기, 발소리, 차량 | 45 | https://kenney.nl/assets/impact-sounds | 2026-11-12 |
| Sci-Fi Sounds 1.0 | 건물 충돌 폭발음, 피격 | 9 | https://kenney.nl/assets/sci-fi-sounds | 2026-11-12 |
| RPG Audio | 던지기, 대시, 점프 | 12 | https://kenney.nl/assets/rpg-audio | 2026-11-12 |
| Interface Sounds 1.0 | 메뉴와 설정 UI, 건물 재생, 뽑기 취소 | 36 | https://kenney.nl/assets/interface-sounds | 2026-11-12 |

## 음악

Juhani Junkala의 "5 Chiptunes (Action)" (Retro Game Music Pack). 작곡가가 CC0로 공개했다(팩에 든 `INFO.txt`: "These music tracks have been released under CC0 creative commons license"). 원본 안내문은 `Assets/ThirdParty/JuhaniJunkala/Music/INFO.txt`에 있다.

| 곡 | 쓰는 곳 | 받은 곳 | 받은 날 |
|---|---|---|---|
| Title Screen | 메뉴 | https://opengameart.org/content/5-chiptunes-action | 2026-11-12 |
| Level 1, Level 2, Level 3 | 전투 (판마다 번갈아) | 같은 곳 | 2026-11-12 |
| Ending | 승리·무승부 결과 화면 | 같은 곳 | 2026-11-12 |

카운트다운 신호음과 승리·패배·무승부 징글, 비·물 소리, 건물을 뽑는 소리(떨리는 소리와 뽑혀 나오는 소리)는 게임이 직접 합성한다.

## 3D 모델

"Low Poly Helicopter", antonmoek. 라이선스는 Sketchfab 페이지 표기로 CC Attribution(Creative Commons Attribution 4.0 International, https://creativecommons.org/licenses/by/4.0/)이며, 출처를 표기하면 상업적 이용과 변경이 가능하다. 출처 안내문은 `Assets/ThirdParty/Antonmoek/LowPolyHelicopter/ATTRIBUTION.txt`에 있다.

| 파일 | 쓰는 곳 | 받은 곳 | 받은 날 |
|---|---|---|---|
| Helicopter.fbx (162,624바이트), Palette.png (30,459바이트) | 판 위를 도는 뉴스 헬기 | https://sketchfab.com/3d-models/low-poly-helicopter-5bbed2de9baa4a13a7faa72653b78b64 | 2026-12-09 |

바꾼 점: 원본 파일은 그대로 두고, 게임을 만들 때 코가 앞을 보게 돌리고 크기를 맞추고, 팔레트 그림의 색을 정점 색으로 옮기고, 몸을 한 메시로 합치고, 날개 둘을 제 가운데를 축으로 도는 메시로 따로 뽑아, 게임의 툰 셰이더와 윤곽선으로 그린다. 코 아래 카메라 뭉치는 이 게임이 만든 것이다.

## 엔진과 패키지

- Unity 6000.3 (Unity Technologies) — Unity 라이선스.
- Netcode for GameObjects, Unity Transport, Input System, Universal Render Pipeline, AI Navigation, Timeline, ProBuilder 6.1.2, Cinemachine 2.10.7 — Unity Companion License.

## 글꼴

도현체(Do Hyeon), 우아한형제들(Woowahan Brothers). 라이선스는 SIL Open Font License 1.1로, 게임에 포함해 배포할 수 있다. 라이선스 전문은 `Assets/ThirdParty/DoHyeon/OFL.txt`에 있다.

| 파일 | 쓰는 곳 | 받은 곳 | 받은 날 |
|---|---|---|---|
| DoHyeon-Regular.ttf (879,764바이트) | 모든 화면의 글자 | https://github.com/google/fonts/tree/main/ofl/dohyeon | 2026-11-22 |

도현체에 없는 글자(드문 한글 음절 등)는 실행하는 PC의 시스템 글꼴(맑은 고딕 등)로 그린다. 시스템 글꼴은 게임에 포함하지 않는다.
