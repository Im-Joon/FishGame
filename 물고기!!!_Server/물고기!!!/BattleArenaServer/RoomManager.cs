using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace BattleArenaServer
{
    /// <summary>한 틱 루프에서 방 배정과 UDP 입력 전달을 처리합니다.</summary>
    internal sealed class RoomManager
    {
        internal const int RoomCapacity = 10;
        private const int NewRoomMinimum = 2;

        private readonly GameServer _server;
        private readonly UdpServer _udp;
        private readonly SaveQueue _saveQueue;
        private readonly List<GameLoop> _rooms = new();
        private readonly List<ClientSession> _waiting = new();
        private readonly Dictionary<int, GameLoop> _roomByPlayer = new();
        private int _nextRoomId;
        private long _tick;
        private long _inputCount;
        private long _rejectCount;
        private long _dropCount;

        internal sealed record RoomStats(long Tick = 0, long InputCount = 0, long RejectCount = 0,
            long DropCount = 0, int ItemCount = 0, int RoomCount = 0, int WaitingCount = 0);

        private volatile RoomStats _stats = new();
        internal RoomStats Stats => _stats;

        internal RoomManager(GameServer server, UdpServer udp, SaveQueue saveQueue)
        {
            _server = server;
            _udp = udp;
            _saveQueue = saveQueue;
        }

        internal async Task RunAsync()
        {
            long previousTick = Stopwatch.GetTimestamp();
            while (true)
            {
                await Task.Delay(GameLoop.TICK_MS);
                long now = Stopwatch.GetTimestamp();
                float seconds = (float)Math.Min(0.1, Stopwatch.GetElapsedTime(previousTick, now).TotalSeconds);
                previousTick = now;
                _tick++;

                RemoveDisconnected();
                while (_udp.Inputs.TryDequeue(out InputCommand command))
                    RouteInput(command);
                MatchWaiting();

                int itemCount = 0;
                foreach (GameLoop room in _rooms)
                {
                    await room.TickAsync(now, seconds);
                    itemCount += room.ItemCount;
                }

                _stats = new RoomStats(_tick, _inputCount, _rejectCount, _dropCount,
                    itemCount, _rooms.Count, _waiting.Count);
            }
        }

        private void RouteInput(InputCommand command)
        {
            _inputCount++;
            ClientSession? player = _server.FindSession(command.PlayerId);
            if (player == null || !player.IsLoggedIn ||
                command.Seq <= player.LastSeq || command.Dx is < -1 or > 1 || command.Dy is < -1 or > 1)
            {
                _rejectCount++;
                return;
            }

            if (player.UdpEndPoint == null)
            {
                player.UdpEndPoint = command.From;
                _waiting.Add(player);
                _ = player.SendAsync(new RoundLobbyPacket { RoundNo = 1 });
            }
            else if (!Equals(player.UdpEndPoint, command.From))
            {
                _rejectCount++;
                return;
            }

            player.LastSeq = command.Seq;
            if (_roomByPlayer.TryGetValue(command.PlayerId, out GameLoop? room) && room.QueueInput(command))
                _dropCount++;
        }

        private void MatchWaiting()
        {
            while (_waiting.Count > 0)
            {
                ClientSession next = _waiting[0];
                if (_server.FindSession(next.PlayerId) != next)
                {
                    _waiting.RemoveAt(0);
                    continue;
                }

                GameLoop? room = null;
                foreach (GameLoop candidate in _rooms)
                {
                    if (!candidate.TryJoin(next))
                        continue;

                    room = candidate;
                    break;
                }
                if (room == null)
                {
                    if (_rooms.Count > 0 && _waiting.Count < NewRoomMinimum)
                        return;

                    room = new GameLoop(++_nextRoomId, _udp, _saveQueue);
                    if (!room.TryJoin(next))
                        return;

                    _rooms.Add(room);
                }

                _roomByPlayer.Add(next.PlayerId, room);
                _waiting.RemoveAt(0);
                Console.WriteLine($"[방 {room.RoomId}] {next.Nickname} 참가 · {room.MemberCount}/{RoomCapacity}");
            }
        }

        private void RemoveDisconnected()
        {
            _waiting.RemoveAll(player => _server.FindSession(player.PlayerId) != player);
            foreach (int id in new List<int>(_roomByPlayer.Keys))
            {
                if (_server.FindSession(id) != null)
                    continue;

                _roomByPlayer[id].RemoveMember(id);
                _roomByPlayer.Remove(id);
            }

            _rooms.RemoveAll(room => room.MemberCount == 0);
        }
    }
}
