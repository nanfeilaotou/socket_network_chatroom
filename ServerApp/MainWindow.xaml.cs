using NetCore;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ServerApp
{
    public partial class MainWindow : Window
    {
        private TcpServer _tcpServer;
        private UdpBase _udpServer;

        // 在 ServerApp 的 MainWindow 构造函数中修改事件绑定：

        public MainWindow()
        {
            InitializeComponent();
            _tcpServer = new TcpServer();
            _udpServer = new UdpBase();

            _tcpServer.ServerLog += (log) => Dispatcher.Invoke(() => AppendTcpLog(log, Brushes.Black));
            _tcpServer.ServerStateChanged += () => Dispatcher.Invoke(RefreshGodView);
            _udpServer.MessageReceived += (remote, msg) => Dispatcher.Invoke(() => AppendUdpLog($"[{remote}]: {msg}", Brushes.DarkCyan));

            // 🚀 自动探测本机的局域网 IPv4 地址并填入输入框
            TxtBindIp.Text = GetLocalIPv4();
        }

        private void RefreshGodView()
        {
            TvRooms.Items.Clear();
            foreach (var kv in _tcpServer.Channels)
            {
                var roomNode = new TreeViewItem { Header = $"🏠 {kv.Key} ({kv.Value.Members.Count}人)", Tag = kv.Key, IsExpanded = true };
                foreach (var member in kv.Value.Members.Values)
                {
                    string suffix = member.Session.ClientId == kv.Value.OwnerId ? " 👑[房主]" : "";
                    roomNode.Items.Add(new TreeViewItem { Header = $"👤 {member.Session.Nickname} ({member.Session.ClientId}){suffix}" });
                }
                TvRooms.Items.Add(roomNode);
            }
        }

        private void MenuDisbandRoom_Click(object sender, RoutedEventArgs e)
        {
            // 精准校验：只有选中的确实是代表“房间”的节点（我们之前给房间节点设置了Tag）才执行
            if (TvRooms.SelectedItem is TreeViewItem item && item.Tag != null)
            {
                string roomName = item.Tag.ToString()!;
                _tcpServer.DisbandRoomForce(roomName);
            }
            else
            {
                // 🚀 弹出友好的报错警告，代替程序崩溃
                MessageBox.Show("请先在树状图中精确选中一个带有 🏠 图标的【频道节点】，然后再执行强制解散操作！", "操作无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private string GetLocalIPv4()
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    return ip.ToString();
                }
            }
            return "127.0.0.1"; // 找不到就默认回环
        }

        private void BtnStartTcp_Click(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtTcpPort.Text, out int port))
            {
                string bindIp = TxtBindIp.Text.Trim();

                try
                {
                    _tcpServer.Start(bindIp, port);

                    // 🚀 修复点：直接把点击的这个按钮本身禁用，无论叫什么名字都不会报错了！
                    ((System.Windows.Controls.Button)sender).IsEnabled = false;

                    TxtBindIp.IsEnabled = false; // 启动后锁定 IP 输入框
                }
                catch (System.Exception ex)
                {
                    MessageBox.Show($"绑定 IP 失败，请检查该 IP 是否属于本机有效局域网地址！\n错误信息: {ex.Message}");
                }
            }
        }

        private void BtnTcpBroadcast_Click(object sender, RoutedEventArgs e)
        {
            string msg = TxtTcpBroadcast.Text.Trim();
            if (string.IsNullOrEmpty(msg)) return;
            _tcpServer.BroadcastSystemMessage(msg);
            TxtTcpBroadcast.Clear();
        }

        private void BtnStartUdp_Click(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtUdpPort.Text, out int port))
            {
                _udpServer.StartReceive(port);
                AppendUdpLog($"UDP 监听服务已在端口 {port} 开启，等待无连接报文...", Brushes.Blue);
                BtnStartUdp.IsEnabled = false;
            }
        }

        private void AppendTcpLog(string text, SolidColorBrush color)
        {
            TcpLogParagraph.Inlines.Add(new Run($"[{DateTime.Now:HH:mm:ss}] {text}\n") { Foreground = color });
            RtbTcpLog.ScrollToEnd();
        }

        private void AppendUdpLog(string text, SolidColorBrush color)
        {
            UdpLogParagraph.Inlines.Add(new Run($"[{DateTime.Now:HH:mm:ss}] {text}\n") { Foreground = color });
            RtbUdpLog.ScrollToEnd();
        }

        protected override void OnClosed(EventArgs e)
        {
            _tcpServer.Stop();
            _udpServer.Close();
            base.OnClosed(e);
        }
    }
}