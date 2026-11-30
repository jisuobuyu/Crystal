using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Server.MirEnvir;

namespace Server.Library.Utils
{
    /// <summary>One queued RPC; executed on the game thread and completed there.</summary>
    internal sealed class GmCall
    {
        public string Op = "";
        public JsonElement Args;
        public string Remote = "";
        public readonly TaskCompletionSource<object> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>
    /// Loopback admin socket for the companion GM panel.
    ///
    /// Threading contract: the socket threads only parse, authorise and queue.
    /// Everything that touches the world runs in Envir.WorkLoop via Drain(),
    /// so no game object is mutated from a foreign thread.
    ///
    /// Wire: [u32 LE length][UTF-8 JSON], request/response with an HMAC handshake.
    /// </summary>
    internal sealed class GmSocketService
    {
        static readonly ConcurrentQueue<GmCall> Pending = new();
        static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

        readonly string _bind;
        readonly int _port;
        readonly byte[] _key;
        TcpListener _listener;
        volatile bool _running;

        public GmSocketService(string bind, int port, string key)
        {
            _bind = string.IsNullOrWhiteSpace(bind) ? "127.0.0.1" : bind;
            _port = port <= 0 ? 6850 : port;
            _key = Encoding.UTF8.GetBytes(key ?? "");
        }

        public bool Enabled => _key.Length >= 16;

        public void Start()
        {
            if (!Enabled)
            {
                Console.WriteLine("[GM] 未配置 GMServiceKey（至少 16 字节），管理接口不启动");
                return;
            }

            try
            {
                _listener = new TcpListener(IPAddress.Parse(_bind), _port);
                _listener.Start();
                _running = true;
                _listener.BeginAcceptTcpClient(Accept, null);
                Console.WriteLine($"[GM] 管理接口已启动：{_bind}:{_port}");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[GM] 管理接口启动失败：" + ex.Message);
            }
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listener = null;
        }

        /// <summary>Runs queued calls on the game thread (called from Envir.WorkLoop).</summary>
        public static void Drain()
        {
            while (Pending.TryDequeue(out var call))
            {
                try
                {
                    call.Completion.TrySetResult(GmCommands.Execute(call.Op, call.Args, call.Remote));
                }
                catch (GmException ex)
                {
                    call.Completion.TrySetResult(new GmFailure(ex.Message));
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[GM] 操作异常：" + ex);
                    call.Completion.TrySetResult(new GmFailure(ex.Message));
                }
            }
        }

        sealed class GmFailure
        {
            public string error { get; }
            public GmFailure(string message) => error = message;
        }

        void Accept(IAsyncResult result)
        {
            if (!_running) return;
            TcpClient client = null;
            try
            {
                client = _listener.EndAcceptTcpClient(result);
                _listener.BeginAcceptTcpClient(Accept, null);
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex)
            {
                Console.WriteLine("[GM] 接受连接失败：" + ex.Message);
                return;
            }

            var thread = new Thread(() => Serve(client)) { IsBackground = true, Name = "gm-socket" };
            thread.Start();
        }

        void Serve(TcpClient client)
        {
            var remote = client.Client.RemoteEndPoint?.ToString() ?? "?";
            try
            {
                client.NoDelay = true;
                using var stream = client.GetStream();
                if (!Handshake(stream, remote)) return;

                while (_running)
                {
                    var payload = ReadFrame(stream);
                    if (payload == null) return;
                    Handle(stream, payload, remote);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GM] 会话结束（{remote}）：{ex.Message}");
            }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        bool Handshake(NetworkStream stream, string remote)
        {
            var hello = ReadFrame(stream);
            if (hello == null) return false;
            using var doc = JsonDocument.Parse(hello);
            if (!doc.RootElement.TryGetProperty("t", out var type) || type.GetString() != "hello") return false;

            var clientNonce = doc.RootElement.TryGetProperty("nonce", out var n) ? n.GetString() : null;
            if (string.IsNullOrEmpty(clientNonce)) return false;

            var serverNonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var serverProof = Proof("S|" + clientNonce + "|" + serverNonce);
            WriteFrame(stream, JsonSerializer.SerializeToUtf8Bytes(new JsonObject
            {
                ["t"] = "challenge",
                ["nonce"] = serverNonce,
                ["proof"] = serverProof,
                ["server"] = "Crystal",
                ["version"] = "1",
            }, Json));

            var auth = ReadFrame(stream);
            if (auth == null) return false;
            using var authDoc = JsonDocument.Parse(auth);
            var proof = authDoc.RootElement.TryGetProperty("proof", out var p) ? p.GetString() : null;
            var expected = Proof("C|" + clientNonce + "|" + serverNonce);
            if (!FixedEquals(proof, expected))
            {
                Console.WriteLine($"[GM] 认证失败：{remote}");
                return false;
            }

            WriteFrame(stream, JsonSerializer.SerializeToUtf8Bytes(new JsonObject
            {
                ["t"] = "ready",
                ["ops"] = new JsonArray("snapshot", "catalog", "execute", "diagnose"),
            }, Json));
            Console.WriteLine($"[GM] 面板已连接：{remote}");
            return true;
        }

        void Handle(NetworkStream stream, byte[] payload, string remote)
        {
            long id = 0;
            string op;
            JsonElement args = default;
            try
            {
                using var doc = JsonDocument.Parse(payload);
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var idValue)) id = idValue.GetInt64();
                op = root.TryGetProperty("op", out var opValue) ? opValue.GetString() : null;
                if (root.TryGetProperty("args", out var argsValue)) args = argsValue.Clone();
            }
            catch (JsonException ex)
            {
                ReplyError(stream, 0, "请求不是合法 JSON：" + ex.Message);
                return;
            }

            if (string.IsNullOrEmpty(op))
            {
                ReplyError(stream, id, "缺少 op");
                return;
            }

            var call = new GmCall { Op = op, Args = args, Remote = remote };
            Pending.Enqueue(call);

            if (!call.Completion.Task.Wait(TimeSpan.FromSeconds(20)))
            {
                ReplyError(stream, id, "服务端处理超时（游戏线程繁忙）");
                return;
            }

            var data = call.Completion.Task.Result;
            if (data is GmFailure failure)
            {
                ReplyError(stream, id, failure.error);
                return;
            }

            var reply = new JsonObject
            {
                ["t"] = "reply",
                ["id"] = id,
                ["ok"] = true,
                ["data"] = JsonSerializer.SerializeToNode(data, Json),
            };
            WriteFrame(stream, JsonSerializer.SerializeToUtf8Bytes(reply, Json));
        }

        static void ReplyError(NetworkStream stream, long id, string message)
        {
            var reply = new JsonObject
            {
                ["t"] = "reply",
                ["id"] = id,
                ["ok"] = false,
                ["error"] = new JsonObject { ["message"] = message },
            };
            WriteFrame(stream, JsonSerializer.SerializeToUtf8Bytes(reply, Json));
        }

        static byte[] ReadFrame(NetworkStream stream)
        {
            var header = new byte[4];
            stream.ReadExactly(header, 0, 4);
            var length = BitConverter.ToUInt32(header, 0);
            if (length == 0 || length > 1 << 20) throw new InvalidDataException("帧长度异常：" + length);
            var body = new byte[length];
            stream.ReadExactly(body, 0, body.Length);
            return body;
        }

        static void WriteFrame(NetworkStream stream, byte[] payload)
        {
            var header = BitConverter.GetBytes((uint)payload.Length);
            stream.Write(header, 0, 4);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        string Proof(string material)
        {
            using var hmac = new HMACSHA256(_key);
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(material)));
        }

        static bool FixedEquals(string left, string right)
        {
            if (left == null || right == null) return false;
            // hex case is not semantically meaningful: normalise before the constant-time compare
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(left.ToUpperInvariant()),
                Encoding.UTF8.GetBytes(right.ToUpperInvariant()));
        }
    }
}
