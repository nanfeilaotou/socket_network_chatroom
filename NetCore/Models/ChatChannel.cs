using System.Collections.Concurrent;
using System.Collections.Generic;
using NetCore.Protocols;

namespace NetCore.Models
{
    public class ChatChannel
    {
        public string ChannelName { get; set; }
        public string OwnerId { get; set; } // 房主ID，极其重要

        // 成员字典，Value 用 Tuple 存入会话和加入时间
        public ConcurrentDictionary<string, (ClientSession Session, long JoinTicks)> Members { get; private set; } = new();

        // 🚀 新增：历史消息缓冲池（最多存50条）
        public List<MessagePacket> History { get; private set; } = new();
        private readonly object _historyLock = new object();

        public ChatChannel(string name, string ownerId)
        {
            ChannelName = name;
            OwnerId = ownerId;
        }

        public void AddHistory(MessagePacket packet)
        {
            lock (_historyLock)
            {
                History.Add(packet);
                if (History.Count > 50) History.RemoveAt(0); // 性能优化：只留最近50条
            }
        }
    }
}