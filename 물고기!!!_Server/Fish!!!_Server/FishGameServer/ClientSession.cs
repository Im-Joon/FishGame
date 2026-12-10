using System;
using System.Net.Sockets;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace FishGameServer
{
    /// <summary>
    /// 클라이언트 한 명과의 연결을 담당
    ///
    /// 클라이언트가 접속할 때마다 이 객체가 하나씩 만들어집니다.
    /// 100명이 접속하면 ClientSession 객체도 100개가 됩니다.
    /// </summary>
    public class ClientSession
    {
        public int PlayerId { get; private set; }
        public string Nickname { get; private set; } = "Unknown";

        // ── 5주차 추가 : 위치 정보 ──
        public float X { get; set; }
        public float Y { get; set; }
        public bool FacingLeft { get; set; }
        public long RespawnAt { get; set; }
        public bool IsAlive => RespawnAt == 0;

        /// <summary>
        /// 이 플레이어의 UDP 주소
        ///
        /// TCP 소켓과 UDP 주소는 별개입니다.
        /// 클라이언트가 UDP로 첫 MOVE 패킷을 보내면 그때 채워집니다.
        /// </summary>
        public System.Net.EndPoint? UdpEndPoint { get; set; }
        private volatile bool _loggedIn;
        internal bool IsLoggedIn => _loggedIn;
        internal string EntryTargetNickname { get; private set; } = "";

        /// <summary>
        /// 마지막으로 받은 시퀀스 번호
        ///
        /// UDP는 순서를 보장하지 않아서
        /// 이것보다 작은 번호가 오면 오래된 패킷이므로 버립니다.
        /// </summary>
        public int LastSeq { get; set; }

        /// <summary>
        /// 마지막으로 "실제로 반영한" 시퀀스 번호 (6주차 추가)
        ///
        /// LastSeq 와 헷갈리기 쉬운데 역할이 다릅니다.
        ///
        ///   LastSeq   받아본 중 가장 큰 번호   — 중복·역순 패킷을 걸러내는 용도
        ///   AckSeq    걸음에 써먹은 번호       — 클라이언트에게 돌려주는 영수증
        ///
        /// 입력은 줄에 쌓여 있다가 틱마다 하나씩 쓰이므로
        /// 보통 AckSeq 가 LastSeq 보다 몇 개 뒤처져 있습니다.
        ///
        /// 이 값을 STATE 로 보내주면 클라이언트가
        /// "서버는 내 152번까지 처리했다" 를 알고
        /// 그 이후 입력만 다시 적용해 자기 예측을 맞춥니다.
        /// </summary>
        public int AckSeq { get; set; }

        public int DirectionX { get; set; }
        public int DirectionY { get; set; }
        public long LastDirectionTick { get; set; }

        /// <summary>
        /// 모은 아이템 개수 (6주차 추가)
        ///
        /// 이 값도 서버만 바꿉니다.
        /// 클라이언트는 결과를 받아서 보여주기만 합니다.
        /// </summary>
        private int _score;

        public int Score
        {
            get => _score;
            set
            {
                _score = value;
                MaxScore = Math.Max(MaxScore, value);
            }
        }

        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int MaxScore { get; private set; }
        public int FoodCount => Coins + Gems;

        internal void ResetRoundStats()
        {
            Score = 0;
            Kills = 0;
            Deaths = 0;
            MaxScore = 0;
            Coins = 0;
            Gems = 0;
        }

        // ── 8주차 추가 ──

        /// <summary>
        /// DB 의 players.id (로그인할 때 채워집니다)
        ///
        /// ★ PlayerId 와 헷갈리지 마세요
        ///
        ///   PlayerId     접속할 때마다 새로 받는 번호   1, 2, 3 ...   (서버를 끄면 사라짐)
        ///   DbPlayerId   DB 에 영원히 남는 번호         홍길동 = 1    (언제 들어와도 같음)
        ///
        /// 판 결과를 저장할 때는 DbPlayerId 를 씁니다.
        /// 0 이면 DB 없이 들어온 손님입니다. 결과가 저장되지 않습니다.
        /// </summary>
        public int DbPlayerId { get; set; }

        /// <summary>DB 에 저장된 최고 점수 (로그인할 때 읽어 옴)</summary>
        public int BestScore { get; set; }

        /// <summary>이번 판에 먹은 코인 · 보석 개수</summary>
        public int Coins { get; set; }
        public int Gems { get; set; }

        /// <summary>닉네임 최대 길이 — players.nickname VARCHAR(20) 과 같아야 합니다</summary>
        public const int MAX_NICKNAME = 20;

        private readonly Socket _socket;
        private bool _isConnected = true;

        public ClientSession(Socket socket, int playerId)
        {
            _socket = socket;
            PlayerId = playerId;
        }

        // ═══════════════════════════════════════
        // 수신 루프 — 클라이언트가 보낸 패킷을 계속 받음
        // ═══════════════════════════════════════
        public async Task RunAsync()
        {
            Console.WriteLine($"[접속] ID:{PlayerId}  {_socket.RemoteEndPoint}");

            try
            {
                while (_isConnected)
                {
                    // 패킷 하나 받기
                    string? json = await PacketHelper.ReceiveAsync(_socket);

                    // null이면 연결이 끊긴 것
                    if (json == null) break;

                    // 패킷 처리
                    await HandlePacketAsync(json);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[에러] ID:{PlayerId}  {ex.GetType().Name}");
            }
            finally
            {
                Disconnect();
            }
        }

        // ═══════════════════════════════════════
        // 패킷 처리
        // ═══════════════════════════════════════
        private async Task HandlePacketAsync(string json)
        {
            // JSON에서 Type만 먼저 꺼내기
            dynamic? packet = JsonConvert.DeserializeObject(json);
            if (packet == null) return;

            int type = (int)packet.Type;

            switch (type)
            {
                case PacketType.REGISTER:
                    await HandleRegisterAsync(json);
                    break;

                case PacketType.LOGIN:
                    await HandleLoginAsync(json);
                    break;

                case PacketType.GLOBAL_RANKING_REQUEST:
                    var rankingRequest = JsonConvert.DeserializeObject<GlobalRankingRequestPacket>(json);
                    if (rankingRequest != null)
                        await SendGlobalRankingAsync(rankingRequest.RequestId);
                    break;

                case PacketType.MATCH_HISTORY_REQUEST:
                    var historyRequest = JsonConvert.DeserializeObject<MatchHistoryRequestPacket>(json);
                    if (historyRequest != null)
                        await SendMatchHistoryAsync(historyRequest.RequestId);
                    break;

                case PacketType.JOIN_BY_NICKNAME:
                    var request = JsonConvert.DeserializeObject<JoinByNicknamePacket>(json);
                    if (request != null && IsLoggedIn)
                        GameServer.Instance.RequestRoomJoin(this, request.Nickname);
                    break;

                default:
                    Console.WriteLine($"[경고] 모르는 패킷 타입: {type}");
                    break;
            }
        }

        private async Task SendGlobalRankingAsync(int requestId)
        {
            var result = new GlobalRankingResultPacket { RequestId = requestId };
            if (!IsLoggedIn || DbPlayerId <= 0)
            {
                result.Error = "Sign in to see the global ranking.";
            }
            else if (!RedisCache.IsAvailable)
            {
                result.Error = "Redis ranking is unavailable.";
            }
            else
            {
                try
                {
                    var top = await RankingCache.TopAsync(10);
                    result.Entries = top.ToArray();
                    result.SelfNickname = Nickname;

                    RankingCache.Entry? own = top.Find(entry => string.Equals(entry.Nickname, Nickname, StringComparison.Ordinal));
                    if (own != null)
                    {
                        result.SelfRank = own.Rank;
                        result.SelfScore = own.Score;
                    }
                    else
                    {
                        int? rank = await RankingCache.RankOfAsync(Nickname);
                        if (rank.HasValue)
                        {
                            double? best = await RedisCache.Db0.SortedSetScoreAsync(RankingCache.KEY, Nickname);
                            if (best.HasValue)
                            {
                                result.SelfRank = rank.Value;
                                result.SelfScore = (int)best.Value;
                            }
                        }
                    }
                }
                catch (StackExchange.Redis.RedisException ex)
                {
                    Console.WriteLine($"[랭킹] Redis 조회 실패: {ex.GetType().Name}");
                    result.Error = "Could not load the global ranking.";
                }
            }
            await SendAsync(result);
        }

        private async Task SendMatchHistoryAsync(int requestId)
        {
            if (!IsLoggedIn || DbPlayerId <= 0)
            {
                await SendAsync(new MatchHistoryResultPacket
                {
                    RequestId = requestId,
                    Error = "Sign in to see match history."
                });
                return;
            }

            var result = new MatchHistoryResultPacket { RequestId = requestId };
            try
            {
                result.Entries = await MatchRepository.GetRecentForPlayerAsync(DbPlayerId);
            }
            catch (MySqlConnector.MySqlException ex)
            {
                Console.WriteLine($"[DB] Match history failed ({ex.Number})");
                result.Error = "Could not load match history.";
            }

            await SendAsync(result);
        }

        private async Task HandleRegisterAsync(string json)
        {
            if (IsLoggedIn || !await CanUseAccountsAsync())
                return;

            RegisterPacket? request = JsonConvert.DeserializeObject<RegisterPacket>(json);
            string loginId = (request?.LoginId ?? "").Trim();
            string nickname = (request?.Nickname ?? "").Trim();
            string password = request?.Password ?? "";
            if (!AccountRepository.IsValidLoginId(loginId) || !AccountRepository.IsValidPassword(password) ||
                nickname.Length is < 1 or > MAX_NICKNAME || nickname.IndexOfAny(new[] { ',', '|', '\r', '\n' }) >= 0)
            {
                await SendAuthResultAsync(false, "Check the login ID, nickname, and password.");
                return;
            }

            try
            {
                await AccountRepository.RegisterAsync(loginId, nickname, password);
                await SendAuthResultAsync(true, "Account created.");
            }
            catch (MySqlConnector.MySqlException ex) when (
                ex.ErrorCode == MySqlConnector.MySqlErrorCode.DuplicateKeyEntry)
            {
                await SendAuthResultAsync(false, "That login ID or nickname is already in use.");
            }
            catch (MySqlConnector.MySqlException ex)
            {
                Console.WriteLine($"[DB] Register failed ({ex.Number})");
                await SendAuthResultAsync(false, "Account database unavailable.");
            }
        }

        private async Task HandleLoginAsync(string json)
        {
            if (IsLoggedIn || !await CanUseAccountsAsync())
                return;

            LoginPacket? login = JsonConvert.DeserializeObject<LoginPacket>(json);
            string loginId = (login?.LoginId ?? "").Trim();
            string password = login?.Password ?? "";
            if (!AccountRepository.IsValidLoginId(loginId) || !AccountRepository.IsValidPassword(password))
            {
                await SendAuthResultAsync(false, "Invalid login ID or password.");
                return;
            }

            PlayerRecord? player;
            try
            {
                player = await AccountRepository.AuthenticateAsync(loginId, password);
            }
            catch (MySqlConnector.MySqlException ex)
            {
                Console.WriteLine($"[DB] Login failed ({ex.Number})");
                await SendAuthResultAsync(false, "Account database unavailable.");
                return;
            }

            if (player == null)
            {
                await SendAuthResultAsync(false, "Invalid login ID or password.");
                return;
            }
            if (!GameServer.Instance.TryClaimAccount(player.Id, PlayerId))
            {
                await SendAuthResultAsync(false, "That account is already connected.");
                return;
            }

            DbPlayerId = player.Id;
            Nickname = player.Nickname;
            BestScore = player.BestScore;
            EntryTargetNickname = (login?.TargetNickname ?? "").Trim();

            try
            {
                await PlayerRepository.TouchLoginAsync(player.Id);
            }
            catch (MySqlConnector.MySqlException ex)
            {
                Console.WriteLine($"[DB] Could not update last login ({ex.Number})");
            }

            Console.WriteLine($"[로그인] {Nickname} (접속번호 {PlayerId} · UID {DbPlayerId})");
            _loggedIn = true;
            await SendAsync(new WelcomePacket
            {
                PlayerId = PlayerId,
                Uid = DbPlayerId,
                Message = $"{Nickname}님, 환영합니다.",
                Nickname = Nickname,
                BestScore = BestScore,
            });

            GameServer.Instance.Broadcast(new NoticePacket
            {
                Type = PacketType.PLAYER_IN,
                Message = $"{Nickname}님이 입장했습니다."
            }, exceptPlayerId: PlayerId);
        }

        private async Task<bool> CanUseAccountsAsync()
        {
            if (_socket.RemoteEndPoint is not System.Net.IPEndPoint peer ||
                !System.Net.IPAddress.IsLoopback(peer.Address))
            {
                await SendAuthResultAsync(false, "Account login is available on localhost only.");
                return false;
            }
            if (!Db.IsAvailable)
            {
                await SendAuthResultAsync(false, "Account database unavailable.");
                return false;
            }
            return true;
        }

        private Task SendAuthResultAsync(bool success, string message)
            => SendAsync(new AuthResultPacket { Success = success, Message = message });

        // ═══════════════════════════════════════
        // 전송
        // ═══════════════════════════════════════
        /// <summary>
        /// [9주차] 인사말 뒤에 붙일 전체 순위 — " · 전체 2위"
        ///
        /// Redis 가 없거나, 랭킹에 없거나(판을 안 해 봄), 실패하면 빈 문자열.
        /// ★ 순위 하나 못 읽었다고 로그인이 실패하면 안 됩니다.
        /// </summary>
        private static async Task<string> RankTextAsync(string nickname)
        {
            if (!RedisCache.IsAvailable) return "";

            try
            {
                // ═══════════════════════════════════════
                // [9주차 TODO 7 · 완성] 로그인 인사에 전체 순위
                //
                //   int? rank = await RankingCache.RankOfAsync(nickname);
                //   rank 가 있으면 " · 전체 N위", 없으면 ""
                // ═══════════════════════════════════════
                int? rank = await RankingCache.RankOfAsync(nickname);
                return rank == null ? "" : $" · 전체 {rank}위";
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>
        /// [10주차] 인사말 뒤에 붙일 지난 판 기록 — " · 지난 판 2위 (18점 · 보석 2개)"
        ///
        /// MongoDB 가 없거나, 판 기록이 없거나, 실패하면 빈 문자열.
        /// </summary>
        private static async Task<string> LastMatchTextAsync(string nickname)
        {
            if (!MongoStore.IsAvailable) return "";

            try
            {
                // ═══════════════════════════════════════
                // TODO 6 : 로그인 인사에 지난 판 기록
                //
                //   1. var recent = await MatchLogRepository.RecentByNicknameAsync(nickname, 1);   ← TODO 3
                //   2. 없으면 ""
                //   3. 있으면 그 판의 players 중 내 것을 찾아서
                //        LogPlayer me = recent[0].Players.Find(p => p.Nickname == nickname)!;
                //        return $" · 지난 판 {me.Ranking}위 ({me.Score}점 · 보석 {me.Gems}개)";
                // ═══════════════════════════════════════
                var recent = await MatchLogRepository.RecentByNicknameAsync(nickname, 1);
                if (recent.Count == 0) return ""; //못적음


                LogPlayer? me = recent[0].Players.Find(p => p.Nickname == nickname);  // ? 안씀
                return me == null ? "" : $"· 지난 판 {me.Ranking}위 ({me.Score}점 · 보석 {me.Gems}개)";  //  return me == null ? "" : 못적음      



            }
            catch (Exception)
            {
                return "";
            }
        }

        private readonly System.Threading.SemaphoreSlim _sendGate = new(1, 1);

        public async Task SendAsync(object packet)
        {
            await _sendGate.WaitAsync();
            try
            {
                if (_isConnected)
                    await PacketHelper.SendAsync(_socket, packet);
            }
            catch
            {
                Disconnect();
            }
            finally
            {
                _sendGate.Release();
            }
        }

        // ═══════════════════════════════════════
        // 연결 종료
        // ═══════════════════════════════════════
        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            Console.WriteLine($"[퇴장] {Nickname} (ID:{PlayerId})");

            try
            {
                _socket.Shutdown(SocketShutdown.Both);
                _socket.Close();
            }
            catch { }

            // 서버에서 제거
            GameServer.Instance.RemoveSession(PlayerId);
            if (DbPlayerId != 0)
                GameServer.Instance.ReleaseAccount(DbPlayerId, PlayerId);

            // 다른 사람들에게 퇴장 알림
            GameServer.Instance.Broadcast(new NoticePacket
            {
                Type = PacketType.PLAYER_OUT,
                Message = $"{Nickname}님이 나갔습니다."
            });
        }
    }
}
