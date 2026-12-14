# Skyline Squabble 검증 서버

판을 돌리지 않는다. 저장 데이터, 결제 영수증, 판 결과, 계정 차단만 검사한다.
**게임에는 연결되어 있지 않다.** 게임 빌드에 들어가는 파일도 없다(`server/`는 Unity가 컴파일하지 않는 폴더다).

- 방식: Azure Functions(Node, v4 프로그래밍 모델) + Azure Table Storage. 언어는 TypeScript.
- 로그인: Unity Authentication 토큰을 검사해 Player ID를 얻는다. 서버가 따로 계정을 만들지 않는다.

## 지금 상태 (2026-12-07)

단위 시험 168개를 통과했고, 개발 PC에서 띄워 HTTP 호출 28개를 확인했다.

확인하지 못한 것:

- 실제 Azure에 띄운 적 없다. Unity·Steam·Google의 실제 서버와 통신한 적도 없다.
  Steam·Google 응답은 문서에 적힌 모양의 가짜 응답으로만 시험했다.
- Azure Functions가 지금 지원하는 Node 버전. 이 컴퓨터의 Node 24.22에서만 돌렸다.

## 이 컴퓨터에서 돌리기

돈이 들지 않는다. Azure 계정도 필요 없다.

```powershell
npm install
```

```powershell
npm test
```

```powershell
npm run build
```

```powershell
npm run smoke
```

`npm run smoke`는 Azurite(저장소 흉내)와 Functions 호스트를 직접 띄우고, 가짜 Unity 토큰으로 경로를 호출한 뒤 둘 다 끈다.
포트 7089, 7098, 10100–10102를 쓴다. 1분쯤 걸린다.

## 폴더

| 경로 | 내용 |
|---|---|
| `rules.json` | 서버가 검사에 쓰는 게임 값. 게임 쪽 값과 같아야 한다(아래 "규칙 값") |
| `products.json` | 상품 목록. 상점이 아직 없어 예시 1개뿐이다 |
| `src/auth.ts` | Unity 토큰 검사 |
| `src/profile.ts` | 저장 데이터|
| `src/rounds.ts`, `src/solo.ts` | 판 결과 대조|
| `src/purchases.ts`, `src/steam.ts`, `src/google.ts` | 결제 영수증|
| `src/bans.ts` | 계정 차단|
| `src/http.ts`, `src/routes.ts`, `src/functions/` | 요청 처리와 경로 등록 |
| `src/store.ts` | 저장소(Azure Table Storage, 시험용 메모리 저장소) |
| `test/` | 단위 시험 |
| `scripts/smoke.ts` | 로컬 실행 확인 |

## 게임이 부르는 경로

모두 `/api` 아래다. 요청마다 `Authorization: Bearer <Unity 액세스 토큰>`을 붙인다
(`AuthenticationService.Instance.AccessToken`). 본문과 응답은 JSON이다.

| 경로 | 보내는 것 | 받는 것 |
|---|---|---|
| `GET profile` | — | `{ profile }` |
| `POST profile/import` | `{ experience, wins, losses, draws, achievements[] }` | `{ profile }`. 한 번만 된다 |
| `POST rounds/{roundId}` | 판 결과(아래) | `{ state, rewarded }` |
| `POST solo/{roundId}` | 판 결과 + `hardAi` | `{ profile }` |
| `POST training/finished` | — | `{ profile }` |
| `GET products` | — | `{ products[] }` |
| `POST steam/link` | `{ ticket }` (16진수) | `{ profile }` |
| `POST steam/purchase` | `{ productId, currency?, language? }` | `{ orderId }` |
| `POST steam/finalize` | `{ orderId }` | `{ granted, profile }` |
| `POST google/verify` | `{ productId, purchaseToken }` | `{ granted, profile }` |

`profile`: `playerId, experience, wins, losses, draws, achievements[8], entitlements[], currency{}, steamId, imported, updatedAt`.
`achievements`의 순서는 게임의 `AchievementKind` 순서다.

### 판 결과

```json
{
  "players": ["<Player ID>", "<Player ID>", null],
  "winner": 0,
  "setWinner": null,
  "seats": [
    { "hits": 3, "largeHits": 1, "slaps": 2, "perfect": true },
    { "hits": 1, "largeHits": 0, "slaps": 0, "perfect": false },
    { "hits": 0, "largeHits": 0, "slaps": 0, "perfect": false }
  ]
}
```

- `players`: 자리 순서. 사람은 Unity Player ID, AI 자리는 `null`.
- `winner`: 이긴 자리. 비기면 `-1`. `setWinner`: 이 판으로 세트를 이긴 자리, 아니면 `null`.
- `roundId`: 매치 ID와 판 번호로 만든다. 참가자 모두가 같은 값을 만들어야 한다. 영문·숫자·`-`·`_` 8~80자.
- 모든 참가자의 게임이 **글자 하나까지 같은 결과**를 보내야 한다.

보상 규칙:

1. 사람 전원이 보고했고 모두 같으면 그 자리에서 보상한다(`state: agreed`).
2. 하나라도 다르면 아무도 못 받는다(`disputed`). 판은 사람이 볼 수 있게 남고, 보고한 사람의 다툼 횟수가 1 오른다.
3. 10분(`reportWindowSeconds`) 안에 전원이 보고하지 않으면 타이머가 닫는다. 그때 2명 이상이 같은 결과면 보고한 사람만 보상하고, 아니면 아무도 못 받는다(`expired`).
4. 보고하지 않은 사람은 보상이 없다.

### 스팀 결제 순서

1. `SteamUser.GetAuthTicketForWebApi("skyline-squabble-server")`로 받은 티켓을 16진수로 `steam/link`에 보낸다(한 번).
2. `steam/purchase` → 서버가 값을 정해 Steam에 주문을 연다. 게임이 보낸 값은 쓰지 않는다.
3. Steam 오버레이에서 플레이어가 승인하면(`MicroTxnAuthorizationResponse_t`) `steam/finalize`를 부른다.
4. 서버가 Steam에서 돈을 받은 것을 확인한 뒤에만 지급한다.

### 구글 결제 순서

1. 결제를 열 때 `setObfuscatedAccountId`에 Player ID의 SHA-256(16진수 64자)을 넣는다. 다른 계정의 영수증을 걸러 내는 값이다.
2. 결제가 끝나면 `google/verify`에 `purchaseToken`을 보낸다.
3. 게임은 acknowledge·consume을 하지 않는다. 서버가 지급한 뒤에 한다.

### 거절 응답

`{ "error": "<코드>" }`와 HTTP 상태로 온다.

| 상태 | 코드 |
|---|---|
| 400 | `bad-json`, `bad-report`, `bad-round-id`, `bad-import`, `too-few-players`, `not-solo`, `bad-ticket`, `bad-order-id`, `bad-purchase-token` |
| 401 | `no-token`, `bad-token`, `wrong-project`, `bad-player` |
| 403 | `banned`(+`until`), `not-in-round`, `solo-not-rewarded`, `bad-steam-ticket`, `example-product`, `google-other-account` |
| 404 | `no-such-product`, `no-such-order`, `google-no-such-purchase` |
| 409 | `already-imported`, `already-reported`, `round-closed`, `other-players`, `steam-linked-elsewhere`, `steam-already-linked`, `steam-not-linked`, `no-price`, `order-failed`, `order-voided`, `google-pending`, `google-not-paid`, `google-token-used` |
| 413 | `too-big` |
| 429 | `solo-day-full` |
| 502 | `steam-failed`(+`steamCode`), `steam-unreachable`, `google-failed`, `google-sign-in-failed` |
| 503 | `not-configured`, `steam-not-configured`, `google-not-configured`, `try-again` |

## 관리 경로

`/api/manage/` 아래다. 플레이어 토큰이 아니라 **함수 앱의 마스터 키**(`x-functions-key` 헤더)가 있어야 한다.
키 없이 부르면 Azure가 401로 막는다(로컬 실행 확인에 들어 있다).

| 경로 | 내용 |
|---|---|
| `POST manage/ban` | `{ playerId, reason, days? 또는 until?, by? }`. 둘 다 없으면 끝이 없는 차단 |
| `POST manage/unban` | `{ playerId }` |
| `GET manage/players/{playerId}` | 프로필(다툼 횟수 포함), 차단, 결제 기록 |
| `GET manage/disputes` | 결과가 달랐던 판 목록 |
| `GET manage/rounds/{roundId}` | 그 판에서 누가 무엇을 보고했는지 |
| `POST manage/void` | `{ platform, orderId }`. 환불된 주문의 지급을 거둔다 |

차단된 플레이어의 요청은 모든 경로에서 `403 banned`로 끝난다.

## 설정 값

`local.settings.example.json`에 이름이 있다. Azure에서는 함수 앱의 "환경 변수"에 넣는다.
`<…>` 모양 그대로 둔 값은 넣지 않은 것으로 본다.

| 이름 | 내용 | 비밀 |
|---|---|---|
| `AzureWebJobsStorage` | Functions가 쓰는 저장소 연결 문자열 | 예 |
| `GAME_STORAGE` | 게임 데이터를 넣을 저장소 연결 문자열 | 예 |
| `UNITY_PROJECT_ID` | Unity Dashboard의 Project ID | 아니오 |
| `UNITY_ISSUER`, `UNITY_JWKS_URL` | 비워 두면 Unity의 주소를 쓴다 | 아니오 |
| `STEAM_APP_ID` | Steam App ID | 아니오 |
| `STEAM_PUBLISHER_KEY` | Steamworks 퍼블리셔 Web API 키 | 예 |
| `STEAM_SANDBOX` | `false`일 때만 실제 결제. 그 밖에는 모두 시험 결제 | 아니오 |
| `STEAM_TICKET_IDENTITY` | 게임이 티켓을 만들 때 넣는 이름과 같아야 한다 | 아니오 |
| `GOOGLE_PACKAGE_NAME` | 안드로이드 패키지 이름 | 아니오 |
| `GOOGLE_SERVICE_ACCOUNT` | 서비스 계정 키 JSON 한 줄 | 예 |

- `UNITY_PROJECT_ID`와 `GAME_STORAGE`가 없으면 모든 경로가 `503 not-configured`다.
- Steam 값이 없으면 Steam 경로만, Google 값이 없으면 Google 경로만 503이다. 나머지는 동작한다.
- 비밀 값은 저장소에 올리지 않는다. `local.settings.json`은 `.gitignore`에 있다.

## Azure에 띄울 때

계정 만들기와 자원 띄우기는 돈과 결제 수단이 걸리므로 준비만 해 두었다.

1. 함수 앱 1개(Node, Flex Consumption 권장).
2. 저장소 계정. 함수 앱용과 게임 데이터용. 테이블은 서버가 처음 쓸 때 만든다.
3. 위 설정 값을 함수 앱에 넣는다.
4. 올리기 전에 `npm run build`. 개발용 도구(`azure-functions-core-tools`는 1.3 GB)가 같이 올라가지 않게 원격 빌드를 쓰거나 `npm prune --omit=dev` 뒤에 올린다.

만드는 테이블: `Players`, `Bans`, `Rounds`, `OpenRounds`, `SoloRounds`, `SoloDays`, `RoundDays`, `Purchases`, `Orders`, `Links`, `Meta`.

저장하는 개인 데이터: Unity Player ID, Steam ID, 경험치·전적·업적, 구매 기록(주문 번호·상품·금액), 차단 사유와 기간, 판 보고 내용.

## 규칙 값

`rules.json`의 값은 게임의 값과 같아야 한다. 한쪽을 바꾸면 다른 쪽도 바꾼다.

| `rules.json` | 게임 |
|---|---|
| `experience.*` | `PlayerExperience` (ForPlaying, ForWinning, PerHit, PerSlap, Most) |
| `roundCountCap` | `GameConfig.RoundCountCap` |
| `maxRecord` | `GameSettings.MaxRecord` |
| `achievementMaxCount` | `AchievementTracker.MaxCount` |
| `achievementKinds` | `AchievementKind`의 순서 |

2026-12-07에 눈으로 맞춰 보았다. 자동으로 맞춰 보는 검사는 없다.

서버에만 있는 값: `rounds.reportWindowSeconds`(600), `rounds.minAgreeingReports`(2), `rounds.rewardedPerDay`(400),
`solo.rewarded`(true), `solo.roundsPerDay`(200), `import.*`(게임 상한과 같음), `requestBodyMost`(16384).
