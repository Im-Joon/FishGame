using System;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FishGameServer
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  [10주차] MongoDB 연결 담당
    ///
    ///  ── MySQL · Redis 와 비교 ──
    ///
    ///              MySQL                 Redis                     MongoDB
    ///    ───────   ───────────────────   ───────────────────────   ─────────────────────────
    ///    연결      함수마다 열고 닫기     ConnectionMultiplexer 하나   MongoClient 하나 (안에 풀)
    ///    이름      데이터베이스 · 테이블   키                          데이터베이스 · 컬렉션
    ///    한 건     한 줄 (칸이 정해짐)     값 하나 · 자료구조           문서 하나 (JSON, 모양 자유)
    ///
    ///  ★ MongoClient 도 Redis 처럼 하나를 끝까지 같이 씁니다.
    ///    안에 커넥션 풀이 있어서 여러 쓰레드가 같이 써도 됩니다. (공식 문서 권장)
    ///
    ///  ★ MongoDB 가 없어도 서버는 뜹니다. 판 로그만 남지 않습니다.
    /// ═══════════════════════════════════════════════
    /// </summary>
    public static class MongoStore
    {
        public const string DB_NAME = "fish_game";
        public const string LOGS_NAME = "match_logs";

        private static IMongoDatabase? _db;

        public static bool IsAvailable => _db != null;

        /// <summary>판 로그 컬렉션 (MySQL 의 테이블 자리)</summary>
        public static IMongoCollection<MatchLog> Logs => _db!.GetCollection<MatchLog>(LOGS_NAME);

        public static async Task<bool> ConnectAsync()
        {
            _db = null;
            string config = Db.MongoConfig;
            if (string.IsNullOrWhiteSpace(config))
            {
                Console.WriteLine("[Mongo] dbsettings.json에 Mongo 주소가 없습니다.");
                return false;
            }

            try
            {
                var client = new MongoClient(config);
                IMongoDatabase db = client.GetDatabase(DB_NAME);
                await db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
                await EnsureIndexesAsync(db.GetCollection<MatchLog>(LOGS_NAME));
                _db = db;
                Console.WriteLine($"[Mongo] 연결 성공 — {DB_NAME}.{LOGS_NAME}");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Mongo] 연결 실패 — {ex.GetType().Name}");
                return false;
            }
        }

        /// <summary>
        /// 인덱스 만들기 (완성본) — 이미 있으면 그냥 지나갑니다
        ///
        ///   ① match_id 는 겹치면 안 됨 (unique)  → 같은 판 로그를 두 번 넣으면 11000 에러
        ///   ② players.nickname + ended_at 내림차순 → "홍길동의 최근 판" 을 빨리
        ///
        ///   MySQL 의 CREATE INDEX 와 같은 일입니다. 없으면 컬렉션 전체를 훑습니다(COLLSCAN).
        /// </summary>
        private static async Task EnsureIndexesAsync(IMongoCollection<MatchLog> logs)
        {
            var keys = Builders<MatchLog>.IndexKeys;
            await logs.Indexes.CreateManyAsync(new[]
            {
                new CreateIndexModel<MatchLog>(keys.Ascending(x => x.MatchId),
                    new CreateIndexOptions { Unique = true, Name = "uq_match_id" }),
                new CreateIndexModel<MatchLog>(keys.Ascending("players.nickname").Descending(x => x.EndedAt),
                    new CreateIndexOptions { Name = "ix_player_recent" }),
            });
        }
    }
}
