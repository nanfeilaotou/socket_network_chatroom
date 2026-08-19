using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NetCore;
using NetCore.Protocols;

namespace ClientApp
{
    // 🚀 高级 UI 数据绑定模型
    public class RoomViewModel : System.ComponentModel.INotifyPropertyChanged
    {
        private int _unread = 0;
        public string Name { get; set; } = "";
        public int MemberCount { get; set; }
        public string OwnerId { get; set; } = "";
        public bool IsJoined { get; set; }

        public int UnreadCount { get => _unread; set { _unread = value; RefreshUI(); } }

        // 动态计算UI样式
        public string DisplayName => Name;
        public string BadgeText => UnreadCount > 0 ? $"{UnreadCount}" : $"{MemberCount}";
        public SolidColorBrush BadgeBgColor => UnreadCount > 0 ? new SolidColorBrush(Color.FromRgb(228, 30, 63)) : new SolidColorBrush(Color.FromRgb(228, 230, 235));
        public SolidColorBrush BadgeTextColor => UnreadCount > 0 ? Brushes.White : Brushes.Black;
        public SolidColorBrush BgColor => IsJoined ? new SolidColorBrush(Color.FromRgb(240, 245, 255)) : Brushes.Transparent;
        public SolidColorBrush TextColor => IsJoined ? new SolidColorBrush(Color.FromRgb(0, 108, 254)) : Brushes.Black;

        public void RefreshUI()
        {
            OnPropertyChanged(nameof(UnreadCount)); OnPropertyChanged(nameof(BadgeText));
            OnPropertyChanged(nameof(BadgeBgColor)); OnPropertyChanged(nameof(BadgeTextColor));
            OnPropertyChanged(nameof(BgColor)); OnPropertyChanged(nameof(TextColor));
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
    }

    // 🚀 新增：成员列表高级UI绑定模型
    public class MemberViewModel
    {
        public string ClientId { get; set; } = "";
        public string Nickname { get; set; } = "";

        // 提取昵称的第一个字作为文字头像
        public string AvatarText => Nickname.Length > 0 ? Nickname.Substring(0, 1).ToUpper() : "?";

        public bool IsOwner { get; set; }

        // 如果是群主，显示皇冠图标
        public string RoleIcon => IsOwner ? "👑" : "";
        public string RoleToolTip => IsOwner ? "频道群主" : "普通成员";
    }

    public partial class MainWindow : Window
    {
        private TcpClientManager _tcpClient;
        private UdpBase _udpClient;
        private string _myLocalEndPoint = "";
        private Dictionary<string, List<BubbleCache>> _historyBuffers = new();
        private HashSet<string> _joinedRooms = new();
        private ObservableCollection<RoomViewModel> _roomsList = new();
        private string _currentActiveChannel = "世界大厅";

        public MainWindow()
        {
            InitializeComponent();
            _tcpClient = new TcpClientManager();
            _udpClient = new UdpBase();
            LstRooms.ItemsSource = _roomsList;
            _joinedRooms.Add("世界大厅");

            _tcpClient.PacketReceived += TcpClient_PacketReceived;
        }

        private void TcpClient_PacketReceived(MessagePacket packet)
        {
            Dispatcher.Invoke(() =>
            {
                switch (packet.Action)
                {
                    case ActionType.Login:
                        _myLocalEndPoint = packet.TargetId;
                        TxtMyName.Text = packet.Content;
                        BtnChangeName.IsEnabled = true;
                        AddBubbleToBuffer("世界大厅", "系统", "✨ 核心链路握手成功，欢迎进入主网。", false, true);
                        break;

                    case ActionType.WorldChat:
                        AddBubbleToBuffer("世界大厅", packet.SenderName, packet.Content, packet.SenderId == _myLocalEndPoint, false);
                        break;

                    case ActionType.RoomChat:
                        AddBubbleToBuffer(packet.TargetId, packet.SenderName, packet.Content, packet.SenderId == _myLocalEndPoint, false);
                        break;

                    case ActionType.PrivateChat:
                        // 🚀 修复3 & 4：不再作为系统通知，而是作为普通消息，写在名称栏！
                        // 并且利用 ContextRoom，把这条私聊精准扔进它原本所属频道的内存里
                        string targetRoom = string.IsNullOrEmpty(packet.ContextRoom) ? _currentActiveChannel : packet.ContextRoom;

                        // 参数 isSystem 改为 false，这样就会显示正常的彩色气泡和名称栏
                        AddBubbleToBuffer(targetRoom, $"{packet.SenderName} (悄悄对你说)", packet.Content, false, false);
                        break;

                    case ActionType.SystemAlert:
                        string alertRoom = string.IsNullOrEmpty(packet.TargetId) ? _currentActiveChannel : packet.TargetId;
                        AddBubbleToBuffer(alertRoom, "📢 系统", packet.Content, false, true);
                        break;

                    case ActionType.RoomMembersSync:
                        if (packet.TargetId == _currentActiveChannel)
                        {
                            var users = JsonSerializer.Deserialize<List<UserInfo>>(packet.Content);

                            // 拿到当前频道的房主ID
                            var curVm = _roomsList.FirstOrDefault(r => r.Name == _currentActiveChannel);
                            string ownerId = curVm?.OwnerId ?? "";

                            // 转换成高级视图模型，并自动标记谁是群主
                            var displayMembers = users!.Where(u => u.ClientId != _myLocalEndPoint)
                                                       .Select(u => new MemberViewModel
                                                       {
                                                           ClientId = u.ClientId,
                                                           Nickname = u.Nickname,
                                                           IsOwner = u.ClientId == ownerId
                                                       }).ToList();

                            LstOnlineUsers.ItemsSource = displayMembers;
                        }
                        break;

                    case ActionType.RoomListSync:
                        var serverRooms = JsonSerializer.Deserialize<List<RoomDTO>>(packet.Content);
                        var serverRoomNames = serverRooms!.Select(r => r.Name).ToList();

                        // 移除被解散的房间
                        for (int i = _roomsList.Count - 1; i >= 0; i--)
                        {
                            var localRoom = _roomsList[i];
                            if (!serverRoomNames.Contains(localRoom.Name))
                            {
                                _roomsList.RemoveAt(i);
                                _historyBuffers.Remove(localRoom.Name);
                                _joinedRooms.Remove(localRoom.Name);
                                if (_currentActiveChannel == localRoom.Name) { LstRooms.SelectedIndex = 0; }
                            }
                        }

                        // 更新或添加房间
                        foreach (var sr in serverRooms!)
                        {
                            var existing = _roomsList.FirstOrDefault(r => r.Name == sr.Name);
                            if (existing != null)
                            {
                                existing.MemberCount = sr.MemberCount;
                                existing.OwnerId = sr.OwnerId;
                                existing.IsJoined = _joinedRooms.Contains(sr.Name);
                                existing.RefreshUI();
                            }
                            else
                            {
                                bool iAmCreator = sr.OwnerId == _myLocalEndPoint;
                                if (iAmCreator) _joinedRooms.Add(sr.Name); // 🚀 创作者自动本地标记为加入！

                                var newVm = new RoomViewModel { Name = sr.Name, MemberCount = sr.MemberCount, OwnerId = sr.OwnerId, IsJoined = iAmCreator };
                                _roomsList.Add(newVm);
                                if (!_historyBuffers.ContainsKey(sr.Name)) _historyBuffers[sr.Name] = new List<BubbleCache>();

                                // 创作者建房后自动跳过去
                                if (iAmCreator) { LstRooms.SelectedItem = newVm; }
                            }
                        }
                        UpdateTopBarState();
                        break;
                }
            });
        }

        private void AddBubbleToBuffer(string channelName, string user, string text, bool isMe, bool isSystem)
        {
            if (!_historyBuffers.ContainsKey(channelName)) _historyBuffers[channelName] = new List<BubbleCache>();
            var cache = new BubbleCache { SenderName = user, Content = text, IsMe = isMe, IsSystem = isSystem };
            _historyBuffers[channelName].Add(cache);

            if (channelName == _currentActiveChannel) { RenderSingleBubble(cache); }
            else
            {
                var bgRoom = _roomsList.FirstOrDefault(r => r.Name == channelName);
                if (bgRoom != null && !isMe && !isSystem) bgRoom.UnreadCount += 1;
            }
        }

        private void LstRooms_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstRooms.SelectedItem is not RoomViewModel vm) return;
            if (_currentActiveChannel == vm.Name && PanelChatContainer.Children.Count > 0) return;

            BtnCancelPrivate_Click(null, null);

            _currentActiveChannel = vm.Name;
            TxtCurrentRoomTitle.Text = $"# {vm.Name}";
            PanelChatContainer.Children.Clear();
            vm.UnreadCount = 0;

            if (_historyBuffers.TryGetValue(vm.Name, out var history)) { foreach (var cache in history) RenderSingleBubble(cache); }
            UpdateTopBarState();
        }

        private void UpdateTopBarState()
        {
            var curVm = _roomsList.FirstOrDefault(r => r.Name == _currentActiveChannel);
            if (curVm == null) return;

            if (_joinedRooms.Contains(_currentActiveChannel))
            {
                TxtTcpMsg.IsEnabled = true; BtnTcpSend.IsEnabled = true;
                BtnJoinRoom.Visibility = Visibility.Collapsed;
                // 🚀 强制同步发送按钮的文字
                BtnTcpSend.Content = $"发送至 {_currentActiveChannel}";
                _ = _tcpClient.SendPacketAsync(new MessagePacket { Action = ActionType.GetRoomMembers, TargetId = _currentActiveChannel });

                // 🚀 权限拆分：房主显示“解散”，成员显示“退出”
                BtnDisbandRoom.Visibility = _currentActiveChannel == "世界大厅" ? Visibility.Collapsed : Visibility.Visible;
                if (curVm.OwnerId == _myLocalEndPoint)
                {
                    BtnDisbandRoom.Content = "🚨 解散频道";
                    BtnDisbandRoom.Foreground = Brushes.White;
                    BtnDisbandRoom.Background = new SolidColorBrush(Color.FromRgb(228, 30, 63));

                    // 🚀 核心：我是群主，显示尊贵徽章
                    BadgeMyOwner.Visibility = Visibility.Visible;
                }
                else
                {
                    BtnDisbandRoom.Content = "🚪 退出频道";
                    BtnDisbandRoom.Foreground = Brushes.Black;
                    BtnDisbandRoom.Background = new SolidColorBrush(Color.FromRgb(228, 230, 235));

                    // 🚀 核心：我不是群主，隐藏徽章
                    BadgeMyOwner.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                TxtTcpMsg.IsEnabled = false; BtnTcpSend.IsEnabled = false;
                BtnJoinRoom.Visibility = Visibility.Visible;
                LstOnlineUsers.ItemsSource = null;
                BtnDisbandRoom.Visibility = Visibility.Collapsed;
            }
        }

        private async void BtnJoinRoom_Click(object sender, RoutedEventArgs e)
        {
            if (_joinedRooms.Contains(_currentActiveChannel)) return;
            _joinedRooms.Add(_currentActiveChannel);
            var vm = _roomsList.FirstOrDefault(r => r.Name == _currentActiveChannel);
            if (vm != null) { vm.IsJoined = true; vm.RefreshUI(); }
            await _tcpClient.SendPacketAsync(new MessagePacket { Action = ActionType.JoinRoom, TargetId = _currentActiveChannel });
            UpdateTopBarState();
        }

        // 🚀 智能处理：退出还是解散？
        private async void BtnDisbandRoom_Click(object sender, RoutedEventArgs e)
        {
            var curVm = _roomsList.FirstOrDefault(r => r.Name == _currentActiveChannel);
            if (curVm == null) return;

            if (curVm.OwnerId == _myLocalEndPoint)
            {
                if (MessageBox.Show($"确定要解散频道 {_currentActiveChannel} 吗？", "房主权限", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    await _tcpClient.SendPacketAsync(new MessagePacket { Action = ActionType.DisbandRoom, TargetId = _currentActiveChannel });
            }
            else
            {
                if (MessageBox.Show($"确定要退出频道 {_currentActiveChannel} 吗？", "退出", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    _joinedRooms.Remove(_currentActiveChannel);
                    curVm.IsJoined = false; curVm.RefreshUI();
                    await _tcpClient.SendPacketAsync(new MessagePacket { Action = ActionType.LeaveRoom, TargetId = _currentActiveChannel });
                    LstRooms.SelectedIndex = 0; // 强行跳回大厅
                }
            }
        }

        private async void MenuKickMember_Click(object sender, RoutedEventArgs e)
        {
            var curVm = _roomsList.FirstOrDefault(r => r.Name == _currentActiveChannel);
            if (curVm == null || curVm.OwnerId != _myLocalEndPoint)
            {
                MessageBox.Show("仅房主可执行踢人操作！");
                return;
            }

            // 🚀 修复点：将 UserInfo 改为 MemberViewModel
            if (LstOnlineUsers.SelectedItem is MemberViewModel targetUser)
            {
                await _tcpClient.SendPacketAsync(new MessagePacket
                {
                    Action = ActionType.KickMember,
                    TargetId = _currentActiveChannel,
                    Content = targetUser.ClientId
                });
            }
        }

        private async void BtnTcpSend_Click(object? sender, RoutedEventArgs? e)
        {
            string msg = TxtTcpMsg.Text.Trim();
            if (string.IsNullOrEmpty(msg)) return;

            if (LstOnlineUsers.SelectedItem is MemberViewModel target)
            {
                // 🚀 修复2：发送私聊包时，必须把当前的频道名通过 ContextRoom 带过去
                await _tcpClient.SendPacketAsync(new MessagePacket
                {
                    Action = ActionType.PrivateChat,
                    TargetId = target.ClientId,
                    ContextRoom = _currentActiveChannel,  // 绑定上下文
                    Content = msg
                });

                // 本地显示格式优化：把私聊提示写在名字区域，isSystem 设为 false
                AddBubbleToBuffer(_currentActiveChannel, $"我 (悄悄对 {target.Nickname} 说)", msg, true, false);
            }
            else
            {
                var pack = new MessagePacket { Action = _currentActiveChannel == "世界大厅" ? ActionType.WorldChat : ActionType.RoomChat, TargetId = _currentActiveChannel, Content = msg };
                await _tcpClient.SendPacketAsync(pack);
            }
            TxtTcpMsg.Clear();
        }

        private void RenderSingleBubble(BubbleCache cache)
        {
            StackPanel wrapper = new StackPanel { Margin = new Thickness(0, 10, 0, 10), HorizontalAlignment = cache.IsMe ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            if (!cache.IsSystem) wrapper.Children.Add(new TextBlock { Text = $"{cache.SenderName} • {cache.Time:HH:mm}", FontSize = 11, Foreground = Brushes.Gray, Margin = new Thickness(5, 0, 5, 4), HorizontalAlignment = cache.IsMe ? HorizontalAlignment.Right : HorizontalAlignment.Left });

            SolidColorBrush bg = cache.IsMe ? new SolidColorBrush(Color.FromRgb(0, 108, 254)) : new SolidColorBrush(Color.FromRgb(240, 242, 245));
            if (cache.IsSystem) bg = new SolidColorBrush(Color.FromRgb(255, 244, 229));

            Border card = new Border { Background = bg, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10), MaxWidth = 400 };
            card.Child = new TextBlock { Text = cache.Content, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = cache.IsMe ? Brushes.White : (cache.IsSystem ? Brushes.SaddleBrown : Brushes.Black) };
            wrapper.Children.Add(card);
            PanelChatContainer.Children.Add(wrapper);
            ScrollerChat.ScrollToEnd();
        }

        private async void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtTcpPort.Text, out int port))
            {
                BtnConnect.IsEnabled = false;
                var connected = await _tcpClient.ConnectAsync(TxtTcpIp.Text, port);
                if (!connected)
                {
                    BtnConnect.IsEnabled = true;
                    MessageBox.Show("无法连接服务器，请检查 IP、端口和服务端状态。");
                }
            }
        }

        private async void BtnChangeName_Click(object sender, RoutedEventArgs e)
        {
            var pack = new MessagePacket { Action = ActionType.UpdateName, Content = TxtMyName.Text.Trim() };
            await _tcpClient.SendPacketAsync(pack);
        }

        private async void BtnCreateRoom_Click(object sender, RoutedEventArgs e)
        {
            string room = TxtNewRoom.Text.Trim();
            if (string.IsNullOrEmpty(room)) return;
            var pack = new MessagePacket { Action = ActionType.CreateRoom, Content = room };
            await _tcpClient.SendPacketAsync(pack);
            TxtNewRoom.Clear();
        }

        private async void BtnUdpSend_Click(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(TxtUdpPort.Text, out int port))
            {
                await _udpClient.SendAsync(TxtUdpIp.Text, port, TxtUdpMsg.Text);
                MessageBox.Show("UDP 数据报已成功单向发射！");
            }
        }

        private void TxtTcpMsg_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) BtnTcpSend_Click(null, null); }
        
        // 当你在右侧列表点选了某个人时触发私聊模式
        private void LstOnlineUsers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstOnlineUsers.SelectedItem != null)
            {
                BtnTcpSend.Content = "发送私聊";
                BtnTcpSend.Background = Brushes.Purple;
                BtnCancelPrivate.Visibility = Visibility.Visible;
            }
        }

        // 取消私聊模式，回到当前的房间群聊
        private void BtnCancelPrivate_Click(object? sender, RoutedEventArgs? e)
        {
            LstOnlineUsers.SelectedItem = null;

            // 恢复发送按钮原本的样式
            BtnTcpSend.Content = $"发送至 {_currentActiveChannel}";
            BtnTcpSend.Background = new SolidColorBrush(Color.FromRgb(0, 108, 254));
            BtnCancelPrivate.Visibility = Visibility.Collapsed;
        }

        // 处理文本框获得焦点：清空提示文字
        private void TxtNewRoom_GotFocus(object sender, RoutedEventArgs e)
        {
            if (TxtNewRoom.Text == "输入新频道名称...")
            {
                TxtNewRoom.Text = "";
                TxtNewRoom.Foreground = Brushes.Black;
            }
        }

        // 处理文本框失去焦点：如果为空，恢复提示文字
        private void TxtNewRoom_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtNewRoom.Text))
            {
                TxtNewRoom.Text = "输入新频道名称...";
                TxtNewRoom.Foreground = Brushes.Gray;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _tcpClient.Dispose();
            _udpClient.Close();
            base.OnClosed(e);
        }
    }
}