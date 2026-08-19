namespace ClientApp
{
    // 用于在内存中缓存已经生成的聊天气泡数据
    public class BubbleCache
    {
        public string SenderName { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public bool IsMe { get; set; }
        public System.DateTime Time { get; set; } = System.DateTime.Now;
        public bool IsSystem { get; set; } // 是否是系统通知
    }
}