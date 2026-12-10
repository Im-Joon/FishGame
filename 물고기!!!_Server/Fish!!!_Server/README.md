# Fish!!!

Fish!!!는 2~10명이 한 방에서 먹이를 모아 몸집을 키우고 점수로 경쟁하는 Unity 멀티플레이 게임입니다. 플레이어가 2명 모이면 3초 준비 카운트다운이 시작됩니다. 경기 중 누군가 300점에 도달하거나 3분이 지나면 라운드가 끝나고 최종 순위를 표시합니다.

- [기존 기획안 — 물고기 게임 1조](https://github.com/Im-Joon/FishGame#readme)
- [GitHub 저장소](https://github.com/Im-Joon/FishGame)
- [서버 개발 브랜치 TICKET-100](https://github.com/Im-Joon/FishGame/tree/TICKET-100)

## 1. 데이터베이스 준비

서버와 클라이언트를 같은 Windows PC에서 테스트할 때는 아래 주소를 사용합니다.

| 서비스 | 로컬 주소 | 용도 |
|---|---|---|
| MySQL | `127.0.0.1:3306` | 회원가입, 로그인, 계정 UID, 경기 결과와 전적 |
| Redis | `127.0.0.1:6379` | 닉네임별 최고 최종 점수와 전체 랭킹 |
| MongoDB | `127.0.0.1:27017` | 먹이 획득, 포식, 리스폰 이벤트 로그 |

1. MySQL, Redis, MongoDB를 실행합니다.
2. MySQL Workbench에서 로컬 MySQL에 접속합니다.
3. `Database/fish_game_schema.sql`을 열고 스크립트 전체를 실행합니다. `fish_game` 데이터베이스와 계정·경기 테이블이 생성됩니다.
4. 기존 `fish_game`을 재사용하고 경기 통계 컬럼이 빠져 있다면 `Database/fish_game_match_stats.sql`도 실행합니다. 새로 생성한 스키마에는 해당 컬럼이 포함되어 있습니다.

## 2. 서버 설정 및 실행

### Visual Studio에서 실행

1. `FishGameServer/dbsettings.sample.json`을 같은 폴더에 복사하고 복사본 이름을 `dbsettings.json`으로 바꿉니다.
2. `ConnectionString`의 `User ID`와 `Password`를 `fish_game`에 접속할 수 있는 로컬 MySQL 계정 정보로 바꿉니다. 다음은 설정 예시입니다.

```json
{
  "ConnectionString": "Server=127.0.0.1;Port=3306;Database=fish_game;User ID=YOUR_LOCAL_MYSQL_USER;Password=YOUR_LOCAL_MYSQL_PASSWORD;Connection Timeout=3;",
  "Redis": "127.0.0.1:6379",
  "Mongo": "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000"
}
```

3. `FishGameServer.sln`을 열고 `FishGameServer` 프로젝트를 시작합니다. 서버는 로그인과 게임 메시지에 TCP `7777`, 이동 입력과 위치 동기화에 UDP `7778`을 사용합니다.
4. 서버 콘솔에서 MySQL·Redis·MongoDB 연결 상태와 TCP·UDP 수신 시작을 확인합니다.

### 실행 파일로 실행

실행 전에 위의 데이터베이스 준비 절차를 완료하고, `FishGameServer.exe`와 같은 폴더에 있는 `dbsettings.json`에 실행 PC의 MySQL 계정과 비밀번호를 입력합니다.
압축을 푼 최상위 폴더에서 `Fish!!!_ServerTest/FishGameServer/bin/Release/net8.0/win-x64/FishGameServer.exe`를 실행합니다.


## 3. Unity 클라이언트 실행

1. 압축을 푼 최상위 폴더에서 `Fish!!!_Client/Fish!!!.exe`를 실행합니다. 두 명으로 테스트하려면 실행 파일을 한 번 더 엽니다.
2. 각 창에서 **F2**를 누르고 서로 다른 계정으로 회원가입하거나 로그인합니다. 같은 계정으로 다시 로그인하면 기존 UID가 유지됩니다.
3. 두 플레이어가 방에 들어오면 3초 카운트다운 후 경기가 시작됩니다. 준비 중 한 명이 나가면 방은 다시 대기 상태로 돌아갑니다.
4. 한 판을 끝내면 최종 순위와 다음 판까지 남은 시간이 표시됩니다. 경기 종료 후 **F5**로 개인 전적을 확인하고, **F6 → Refresh**로 전체 랭킹과 내 순위를 확인합니다.

| 키 | 기능 |
|---|---|
| `W`, `A`, `S`, `D` | 물고기 이동 |
| `F2` | Fish!!! 서버 로그인 및 참가 |
| `F4` | 진행 중인 방에 닉네임으로 참가 |
| `F5` | 로그인 계정의 최근 경기 전적 |
| `F6` | 전체 상위 10명과 내 순위 |
| `Esc` | 전적 또는 랭킹 화면 닫기 |

## 4. 수업 내용 적용

- **TCP와 UDP**를 사용해 계정 인증·라운드 메시지와 실시간 이동·위치 동기화를 처리했습니다.
- **서버 권위 방식**으로 물고기 이동, 먹이 획득, 포식, 점수 변화와 리스폰을 판정합니다. 먹이, 점수, 라운드 타이머는 방마다 따로 관리합니다.
- **MySQL**에 계정과 경기 결과를 저장합니다. 전적에는 순위, 최종 점수, 킬, 데스, 경기 중 최고 점수, 먹이 획득 수가 포함됩니다.
- **MongoDB**에 경기 이벤트를 저장하고, MySQL 경기 ID로 결과와 이벤트 로그를 연결합니다.
- **Redis**에 닉네임별로 완료한 경기의 최고 최종 점수를 저장합니다. Unity에서 전체 상위 10명과 본인 순위를 조회할 수 있습니다.