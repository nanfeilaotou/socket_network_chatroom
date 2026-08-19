using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NetCore.Protocols;

namespace NetCore
{
    public sealed class TcpClientManager : IDisposable
    {
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private TcpClient? _client;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private int _disconnectSignaled;

        public event Action<MessagePacket>? PacketReceived;
        public event Action? Disconnected;

        public async Task<bool> ConnectAsync(string ip, int port)
        {
            Disconnect();
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(ip, port);
                var stream = client.GetStream();
                _client = client;
                _reader = new StreamReader(stream);
                _writer = new StreamWriter(stream) { AutoFlush = true };
                Interlocked.Exchange(ref _disconnectSignaled, 0);
                _ = Task.Run(ReceiveLoopAsync);
                return true;
            }
            catch
            {
                client.Dispose();
                return false;
            }
        }

        private async Task ReceiveLoopAsync()
        {
            var reader = _reader;
            if (reader is null)
            {
                return;
            }

            try
            {
                while (true)
                {
                    var jsonLine = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(jsonLine))
                    {
                        break;
                    }

                    var packet = MessagePacket.FromJson(jsonLine);
                    if (packet is not null)
                    {
                        PacketReceived?.Invoke(packet);
                    }
                }
            }
            catch (Exception exception) when (
                exception is IOException or ObjectDisposedException)
            {
                // 远端异常断开与主动关闭都统一进入 finally 清理。
            }
            finally
            {
                Disconnect();
                if (Interlocked.Exchange(ref _disconnectSignaled, 1) == 0)
                {
                    Disconnected?.Invoke();
                }
            }
        }

        public async Task SendPacketAsync(MessagePacket packet)
        {
            ArgumentNullException.ThrowIfNull(packet);
            await _sendLock.WaitAsync();
            try
            {
                var client = _client;
                var writer = _writer;
                if (client is null || writer is null || !client.Connected)
                {
                    return;
                }

                await writer.WriteLineAsync(packet.ToJson());
            }
            catch (Exception exception) when (
                exception is IOException or ObjectDisposedException)
            {
                Disconnect();
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public void Disconnect()
        {
            var reader = Interlocked.Exchange(ref _reader, null);
            var writer = Interlocked.Exchange(ref _writer, null);
            var client = Interlocked.Exchange(ref _client, null);

            reader?.Dispose();
            writer?.Dispose();
            client?.Dispose();
        }

        public void Dispose()
        {
            Disconnect();
            _sendLock.Dispose();
        }
    }
}
