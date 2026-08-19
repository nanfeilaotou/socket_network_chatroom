using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using NetCore.Models;
using NetCore.Protocols;

namespace NetCore
{
    public class TcpServer
    {
        private TcpListener? _listener;
        private bool _isRunning;

        public ConcurrentDictionary<string, ClientSession> OnlineUsers { get; private set; } = new();
        public ConcurrentDictionary<string, ChatChannel> Channels { get; private set; } = new();

        public event Action<string>? ServerLog;
        public event Action? ServerStateChanged; // 通知服务端UI刷新树形图

        // 🚀 修改：参数增加 string ip
        public void Start(string ip, int port)
        {
            if (_isRunning)
            {
                throw new InvalidOperationException("TCP 服务器已经在运行。");
            }

            Channels.TryAdd("世界大厅", new ChatChannel("世界大厅", "System"));

            // 🚀 核心修复：将 IPAddress.Any 换成显式解析你传入的局域网 IP
            IPAddress targetIp = IPAddress.Parse(ip);
            _listener = new TcpListener(targetIp, port);

            _listener.Start();
            _isRunning = true;
            ServerLog?.Invoke($"[核心] 服务器启动，已绑定 IP: {ip} ，监听端口: {port}");
            Task.Run(AcceptClientsAsync);
        }

        private async Task AcceptClientsAsync()
        {
            while (_isRunning && _listener != null)
            {
                try
                {
                    TcpClient socket = await _listener.AcceptTcpClientAsync();
                    string clientId = socket.Client.RemoteEndPoint!.ToString()!;
                    ClientSession newSession = new ClientSession(socket, clientId, "游客_" + new Random().Next(1000, 9999));

                    OnlineUsers.TryAdd(clientId, newSession);
                    Channels["世界大厅"].Members.TryAdd(clientId, (newSession, DateTime.Now.Ticks));

                    ServerLog?.Invoke($"[连入] {clientId} ({newSession.Nickname})");
                    ServerStateChanged?.Invoke();

                    var loginPack = new MessagePacket { Action = ActionType.Login, TargetId = clientId, Content = newSession.Nickname };
                    _ = newSession.SendPacketAsync(loginPack.ToJson());

                    SyncSpecificRoomMembers(Channels["世界大厅"]);
                    SyncRoomListToAll();

                    _ = Task.Run(() => ReceiveAndRouteAsync(newSession));
                }
                catch { break; }
            }
        }

        private async Task ReceiveAndRouteAsync(ClientSession session)
        {
            using StreamReader reader = new StreamReader(session.Socket.GetStream());
            try
            {
                while (_isRunning)
                {
                    string? jsonLine = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(jsonLine)) break;

                    MessagePacket? packet = MessagePacket.FromJson(jsonLine);
                    if (packet != null)
                    {
                        packet.SenderId = session.ClientId;
                        packet.SenderName = session.Nickname;
                        RoutePacket(session, packet);
                    }
                }
            }
            catch { }
            finally
            {
                session.Dispose();
                OnlineUsers.TryRemove(session.ClientId, out _);
                foreach (var channel in Channels.Values)
                {
                    channel.Members.TryRemove(session.ClientId, out _);
                    SyncSpecificRoomMembers(channel);
                }
                ServerLog?.Invoke($"[断开] {session.Nickname} 离线。");
                ServerStateChanged?.Invoke();
            }
        }

        private void RoutePacket(ClientSession sender, MessagePacket packet)
        {
            switch (packet.Action)
            {
                case ActionType.UpdateName:
                    sender.Nickname = packet.Content;
                    ServerStateChanged?.Invoke();
                    foreach (var chan in Channels.Values.Where(c => c.Members.ContainsKey(sender.ClientId)))
                        SyncSpecificRoomMembers(chan);
                    break;

                case ActionType.WorldChat:
                    if (Channels.TryGetValue("世界大厅", out var world)) { world.AddHistory(packet); BroadcastToChannel(world, packet); }
                    break;

                case ActionType.RoomChat:
                    if (Channels.TryGetValue(packet.TargetId, out var targetChan) && targetChan.Members.ContainsKey(sender.ClientId))
                    {
                        targetChan.AddHistory(packet);
                        BroadcastToChannel(targetChan, packet);
                    }
                    break;

                case ActionType.JoinRoom:
                    if (Channels.TryGetValue(packet.TargetId, out var channel))
                    {
                        if (channel.Members.TryAdd(sender.ClientId, (sender, DateTime.Now.Ticks)))
                        {
                            ServerLog?.Invoke($"[频道] {sender.Nickname} 加入了 {channel.ChannelName}");
                            // 🚀 播报新成员加入
                            BroadcastToChannel(channel, new MessagePacket { Action = ActionType.SystemAlert, TargetId = channel.ChannelName, Content = $"✨ [{sender.Nickname}] 加入了频道！" });
                            SyncSpecificRoomMembers(channel);
                            SyncRoomListToAll(); // 刷新大厅所有人看到的该房间人数
                            ServerStateChanged?.Invoke();
                        }
                    }
                    break;

                // 🚀 新增：退出频道逻辑
                case ActionType.LeaveRoom:
                    if (Channels.TryGetValue(packet.TargetId, out var lChan))
                    {
                        if (lChan.Members.TryRemove(sender.ClientId, out _))
                        {
                            ServerLog?.Invoke($"[频道] {sender.Nickname} 退出了 {lChan.ChannelName}");
                            BroadcastToChannel(lChan, new MessagePacket { Action = ActionType.SystemAlert, TargetId = lChan.ChannelName, Content = $"👋 [{sender.Nickname}] 退出了频道。" });
                            SyncSpecificRoomMembers(lChan);
                            SyncRoomListToAll();
                            ServerStateChanged?.Invoke();
                        }
                    }
                    break;

                case ActionType.CreateRoom:
                    string roomName = packet.Content.Trim();
                    if (!Channels.ContainsKey(roomName))
                    {
                        var newChannel = new ChatChannel(roomName, sender.ClientId);
                        // 🚀 核心修复：创建者默认直接塞进该频道！
                        newChannel.Members.TryAdd(sender.ClientId, (sender, DateTime.Now.Ticks));
                        Channels.TryAdd(roomName, newChannel);

                        ServerLog?.Invoke($"[建房] {sender.Nickname} 创建了 {roomName}");
                        SyncRoomListToAll();
                        ServerStateChanged?.Invoke();
                    }
                    break;

                case ActionType.KickMember:
                    if (Channels.TryGetValue(packet.TargetId, out var kRoom) && kRoom.OwnerId == sender.ClientId)
                    {
                        if (kRoom.Members.TryRemove(packet.Content, out var victim))
                        {
                            _ = victim.Session.SendPacketAsync(new MessagePacket { Action = ActionType.SystemAlert, Content = $"您已被群主移出频道 [{packet.TargetId}]" }.ToJson());
                            BroadcastToChannel(kRoom, new MessagePacket { Action = ActionType.SystemAlert, TargetId = kRoom.ChannelName, Content = $"👢 群主将 [{victim.Session.Nickname}] 踢出了频道。" });
                            SyncSpecificRoomMembers(kRoom);
                            SyncRoomListToAll();
                            ServerStateChanged?.Invoke();
                        }
                    }
                    break;

                case ActionType.DisbandRoom:
                    if (packet.TargetId != "世界大厅" && Channels.TryGetValue(packet.TargetId, out var dRoom) && dRoom.OwnerId == sender.ClientId)
                    {
                        var alertPack = new MessagePacket { Action = ActionType.SystemAlert, Content = $"🚨 频道 [{packet.TargetId}] 已被群主解散！" }.ToJson();
                        foreach (var m in dRoom.Members.Values) _ = m.Session.SendPacketAsync(alertPack);
                        Channels.TryRemove(packet.TargetId, out _);
                        SyncRoomListToAll();
                        ServerStateChanged?.Invoke();
                    }
                    break;

                case ActionType.GetRoomMembers:
                    if (Channels.TryGetValue(packet.TargetId, out var reqChan))
                    {
                        var list = reqChan.Members.Values.OrderBy(m => m.JoinTicks).Select(m => new UserInfo { ClientId = m.Session.ClientId, Nickname = m.Session.Nickname }).ToList();
                        _ = sender.SendPacketAsync(new MessagePacket { Action = ActionType.RoomMembersSync, TargetId = reqChan.ChannelName, Content = JsonSerializer.Serialize(list) }.ToJson());
                    }
                    break;

                case ActionType.PrivateChat:
                    if (OnlineUsers.TryGetValue(packet.TargetId, out var pTarget)) _ = pTarget.SendPacketAsync(packet.ToJson());
                    break;
            }
        }

        private void SyncRoomListToAll()
        {
            // 🚀 改为下发 RoomDTO
            var rooms = Channels.Values.Select(c => new RoomDTO { Name = c.ChannelName, MemberCount = c.Members.Count, OwnerId = c.OwnerId }).ToList();
            var pack = new MessagePacket { Action = ActionType.RoomListSync, Content = JsonSerializer.Serialize(rooms) };
            string json = pack.ToJson();
            foreach (var user in OnlineUsers.Values) _ = user.SendPacketAsync(json);
        }

        private void BroadcastToChannel(ChatChannel channel, MessagePacket packet)
        {
            string json = packet.ToJson();
            foreach (var member in channel.Members.Values)
            {
                _ = member.Session.SendPacketAsync(json);
            }
        }

        // 🚀 修复全服广播：直接遍历所有在线的独立 Socket 发送
        public void BroadcastSystemMessage(string msg)
        {
            var pack = new MessagePacket { Action = ActionType.SystemAlert, SenderName = "📢系统管理员", Content = msg };
            string json = pack.ToJson();
            foreach (var user in OnlineUsers.Values)
            {
                _ = user.SendPacketAsync(json);
            }
            ServerLog?.Invoke($"[全服系统广播]: {msg}");
        }

        private void SyncSpecificRoomMembers(ChatChannel channel)
        {
            // 按加入时间戳排序
            var list = channel.Members.Values.OrderBy(m => m.JoinTicks).Select(m => new UserInfo { ClientId = m.Session.ClientId, Nickname = m.Session.Nickname }).ToList();
            var pack = new MessagePacket { Action = ActionType.RoomMembersSync, TargetId = channel.ChannelName, Content = JsonSerializer.Serialize(list) };
            BroadcastToChannel(channel, pack);
        }

        public void DisbandRoomForce(string roomName)
        {
            if (roomName != "世界大厅" && Channels.TryRemove(roomName, out var room))
            {
                ServerLog?.Invoke($"[超级管理] 服务器强制解散了 {roomName}");
                SyncRoomListToAll();
                ServerStateChanged?.Invoke();
            }
        }

        public void Stop()
        {
            _isRunning = false;
            _listener?.Stop();
            _listener = null;

            foreach (var session in OnlineUsers.Values)
            {
                session.Dispose();
            }

            OnlineUsers.Clear();
            Channels.Clear();
            ServerStateChanged?.Invoke();
        }
    }
}