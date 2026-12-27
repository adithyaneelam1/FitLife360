using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FitLife360.Tests.Services
{
    /// <summary>A small HTTP server that answers every request with the same lines, one request at a time.</summary>
    internal sealed class FakeOllama : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly string _status;
        private readonly string[] _lines;
        private readonly int _hangMs;
        private readonly int _pauseMs;
        private readonly List<string> _requests = new List<string>();
        private readonly ManualResetEventSlim _clientLeft = new ManualResetEventSlim();

        /// <param name="hangMs">Waits this long after the lines instead of finishing.</param>
        /// <param name="port">0 = any free port.</param>
        /// <param name="pauseMs">Pause after each line.</param>
        public FakeOllama(string status, string[] lines, int hangMs = 0, int port = 0, int pauseMs = 0)
        {
            _status = status;
            _lines = lines;
            _hangMs = hangMs;
            _pauseMs = pauseMs;
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
            Task.Run(ServeAsync);
        }

        public string Url { get; }

        /// <summary>Headers and body of every request so far.</summary>
        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_requests)
                {
                    return _requests.ToArray();
                }
            }
        }

        /// <summary>A closed connection is what makes the real model stop.</summary>
        public bool WaitUntilClientLeft() => _clientLeft.Wait(10000);

        public void Dispose() => _listener.Stop();

        private async Task ServeAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (ex is ObjectDisposedException || ex is SocketException)
                {
                    return;
                }

                using (client)
                {
                    try
                    {
                        await AnswerAsync(client.GetStream());
                    }
                    catch (IOException)
                    {
                        _clientLeft.Set();
                    }
                }
            }
        }

        private async Task AnswerAsync(NetworkStream stream)
        {
            var buffer = new byte[65536];
            var request = new MemoryStream();
            string text;
            do
            {
                var read = await stream.ReadAsync(buffer, 0, buffer.Length);
                if (read == 0)
                {
                    return;
                }

                request.Write(buffer, 0, read);
                text = Encoding.UTF8.GetString(request.ToArray());
                if (text.Contains("Expect: 100-continue") && text.EndsWith("\r\n\r\n"))
                {
                    await SendAsync(stream, "HTTP/1.1 100 Continue\r\n\r\n");
                }
            }
            while (!text.EndsWith("}}")); // the body ends with its options

            lock (_requests)
            {
                _requests.Add(text);
            }

            await SendAsync(stream, "HTTP/1.1 " + _status + "\r\nContent-Type: application/x-ndjson\r\nConnection: close\r\nTransfer-Encoding: chunked\r\n\r\n");
            foreach (var line in _lines)
            {
                await SendAsync(stream, Encoding.UTF8.GetByteCount(line + "\n").ToString("x") + "\r\n" + line + "\n\r\n");
                await Task.Delay(_pauseMs);
            }

            if (_hangMs > 0)
            {
                var closed = stream.ReadAsync(buffer, 0, 1);
                if (await Task.WhenAny(closed, Task.Delay(_hangMs)) == closed)
                {
                    _clientLeft.Set();
                }

                return;
            }

            await SendAsync(stream, "0\r\n\r\n");
        }

        private static Task SendAsync(Stream stream, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            return stream.WriteAsync(bytes, 0, bytes.Length);
        }
    }
}
