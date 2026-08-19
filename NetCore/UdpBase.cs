using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace NetCore
{
    public class UdpBase
    {
        private UdpClient? _udpClient;
        private bool _isListening;

        public event Action<string, string>? MessageReceived;

        public void StartReceive(int localPort)
        {
            if (_isListening) return;
            _udpClient = new UdpClient(localPort);
            _isListening = true;
            Task.Run(ReceiveLoopAsync);
        }

        private async Task ReceiveLoopAsync()
        {
            while (_isListening && _udpClient != null)
            {
                try
                {
                    UdpReceiveResult result = await _udpClient.ReceiveAsync();
                    string message = Encoding.UTF8.GetString(result.Buffer);
                    MessageReceived?.Invoke(result.RemoteEndPoint.ToString(), message);
                }
                catch
                {
                    break;
                }
            }
        }

        public async Task SendAsync(string targetIp, int targetPort, string message)
        {
            // 客户端临时发包使用随机端口，发完即关闭，不占死资源
            using UdpClient client = new UdpClient();
            byte[] data = Encoding.UTF8.GetBytes(message);
            await client.SendAsync(data, data.Length, targetIp, targetPort);
        }

        public void Close()
        {
            _isListening = false;
            _udpClient?.Close();
            _udpClient = null;
        }
    }
}