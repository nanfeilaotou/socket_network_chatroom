using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace NetCore.Models
{
    public sealed class ClientSession : IDisposable
    {
        private readonly StreamWriter _writer;
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private int _disposed;

        public ClientSession(TcpClient socket, string clientId, string nickname)
        {
            Socket = socket;
            ClientId = clientId;
            Nickname = nickname;
            _writer = new StreamWriter(socket.GetStream()) { AutoFlush = true };
        }

        public TcpClient Socket { get; }

        public string ClientId { get; }

        public string Nickname { get; set; }

        public async Task SendPacketAsync(string jsonLine)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            await _sendLock.WaitAsync();
            try
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    await _writer.WriteLineAsync(jsonLine);
                }
            }
            catch (Exception exception) when (
                exception is IOException or ObjectDisposedException or SocketException)
            {
                // 接收循环负责移除已经断开的会话。
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _writer.Dispose();
            Socket.Dispose();
        }
    }
}
