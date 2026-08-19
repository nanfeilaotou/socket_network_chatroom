using System;
using System.Text.Json;

namespace NetCore.Protocols
{
    public enum ActionType
    {
        Login, UpdateName, WorldChat, RoomChat, PrivateChat,
        CreateRoom, JoinRoom, LeaveRoom,
        RoomListSync, RoomMembersSync, SystemAlert, GetRoomMembers,
        KickMember, DisbandRoom
    }

    public class MessagePacket
    {
        public ActionType Action { get; set; }
        public string SenderId { get; set; } = string.Empty;
        public string SenderName { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;

        // 🚀 新增：私聊专属的上下文绑定，记录这条私聊是在哪个频道里发出的
        public string ContextRoom { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.Now;

        public string ToJson() => JsonSerializer.Serialize(this);
        public static MessagePacket? FromJson(string json)
        {
            try { return JsonSerializer.Deserialize<MessagePacket>(json); } catch { return null; }
        }
    }

    public class UserInfo
    {
        public string ClientId { get; set; } = string.Empty;
        public string Nickname { get; set; } = string.Empty;
        public long JoinTicks { get; set; }
    }

    public class RoomDTO
    {
        public string Name { get; set; } = string.Empty;
        public int MemberCount { get; set; }
        public string OwnerId { get; set; } = string.Empty;
    }
}