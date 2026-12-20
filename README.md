# Skyline Squabble (빌딩 던지는 말랑괴수)

거대하고 말랑한 괴수가 도시의 빌딩을 통째로 뽑아 상대에게 던지는 3인칭 2~4인 대전 게임.

![홈 화면](docs/images/home.png)

![건물을 던지는 장면](docs/images/throw.png)

## 게임

- 건물을 뽑아 들고 상대에게 던진다. 큰 건물일수록 세지만 뽑는 데 오래 걸리고 들면 느려진다.
- 부서진 자리에는 건물이 다시 자란다.
- 한 판은 150초. 마지막까지 서 있거나, 시간이 끝났을 때 체력이 가장 많으면 이긴다. 먼저 두 판을 이기면 세트를 가져간다.
- 판 도중 간식, 뿅망치, 물총, 관람차 탑승권이 솟는다.
- 혼자 하기(AI 상대 1~3명), 훈련장, 온라인 대전.

## 플랫폼

- Windows 10/11 (64비트): 키보드·마우스, 게임패드
- Android (arm64): 화면 컨트롤러

## 내려받아 실행하기

[릴리스](https://github.com/chani088x/skyline-squabble-game/releases)에서 Windows용 zip을 받아 압축을 풀고 `SkylineSquabble3P.exe`를 실행한다. 서명되지 않은 실행 파일이라 Windows가 경고를 띄울 수 있다.

## 조작

| | 키보드·마우스 | 게임패드 |
|---|---|---|
| 이동 | W A S D | 왼쪽 스틱 |
| 시점 | 마우스 | 오른쪽 스틱 |
| 뽑기·던지기 | 마우스 왼쪽 | RT |
| 따귀 | 마우스 오른쪽 | RB |
| 점프 (공중에서 한 번 더) | Space | A |
| 대시 | 왼쪽 Shift | X |
| 놓기 (뽑는 중이면 취소) | Q | B |
| 간식 먹기 | E | 방향 패드 왼쪽 |
| 관람차 타기 (탑승권) | F | Y |
| 일시정지·설정 | Esc | Start |

## 온라인 대전

방을 만들면 온라인 방 목록에 뜨고, 다른 사람이 목록에서 골라 들어온다. 둘 이상이 모두 준비하면 시작한다. Unity Lobby와 Relay를 쓴다.

## 만들기

Unity **6000.3.20f1** (6.3 LTS)에서 프로젝트 폴더를 연다. 아래 명령은 프로젝트 폴더에서, Unity 편집기를 닫은 상태로 실행한다.

단위 시험:

```
Unity.exe -batchmode -runTests -projectPath . -buildTarget Win64 -testPlatform EditMode -testResults test-results/editmode.xml -logFile Logs/test-editmode.log
```

Windows 빌드:

```
Unity.exe -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod SkylineSquabble.EditorTools.ProjectBuilder.RebuildAndBuildRelease -logFile Logs/build-release.log
```

Android APK (디버그 서명):

```
Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod SkylineSquabble.EditorTools.ProjectBuilder.RebuildAndBuildAndroid -logFile Logs/build-android.log
```

## 폴더

| 경로 | 내용 |
|---|---|
| `Assets/Game/` | 게임 코드와 에셋 |
| `Assets/Tests/EditMode/` | 단위 시험 |
| `Assets/ThirdParty/` | 외부 에셋 |
| `art/`, `tools/blender/` | Blender 원본과 모델을 만드는 스크립트 |
| `server/` | 검증 서버 (게임에는 아직 연결되어 있지 않다) |
| `tools/` | 자동 시나리오 실행, 빌드 묶기 |
| `production/releases/package/` | 빌드에 함께 들어가는 안내문 |

코드 주석에 나오는 `design/`, `docs/`, `production/` 문서와 스토리 번호는 공개하지 않은 개발 기록을 가리킨다.

## 개발 도구

Claude Code와 [Claude Code Game Studios](https://github.com/Donchitos/Claude-Code-Game-Studios)를 써서 개발했다.

## 라이선스

소스를 볼 수 있지만 오픈소스가 아니다. 허락 없이 복사해 쓰거나 과제로 제출할 수 없다. 자세한 범위는 [LICENSE](LICENSE), 외부 에셋의 출처와 라이선스는 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)에 있다.
