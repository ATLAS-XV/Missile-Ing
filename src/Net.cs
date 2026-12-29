// The local server: one token, one session, only addresses of this network.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MissileIng
{
    enum Mode { Send, Receive }

    sealed class Offer
    {
        public string Id, Name, Path, Type;
        public long Size;
    }

    sealed class DoneFile
    {
        public string Name, Path;
        public long Size;
    }

    sealed class Net : IDisposable
    {
        public const int FirstPort = 17890;
        public Mode Mode;
        public string Token, Url, Address;
        public int Port;
        public long Moved, Total;
        public string Current = "";
        public volatile bool Live;
        public readonly List<Offer> Offers = new List<Offer>();
        public readonly List<DoneFile> Received = new List<DoneFile>();
        public string Folder;

        readonly List<TcpListener> listeners = new List<TcpListener>();
        readonly object gate = new object();

        public static List<string> Addresses()
        {
            List<string> found = new List<string>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string nicName = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    if (nicName.Contains("nordlynx") || nicName.Contains("nordvpn") || nicName.Contains("tailscale") || nicName.Contains("openvpn") || nicName.Contains("wireguard") || nicName.Contains("wintun") || nicName.Contains("tap-") || nicName.Contains("vpn")) continue;
                    IPInterfaceProperties props = nic.GetIPProperties();
                    bool gateway = false;
                    foreach (GatewayIPAddressInformation g in props.GatewayAddresses)
                        if (g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) gateway = true;
                    foreach (UnicastIPAddressInformation uni in props.UnicastAddresses)
                    {
                        if (uni.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (!IsLocal(uni.Address)) continue;
                        string ip = uni.Address.ToString();
                        if (found.Contains(ip)) continue;
                        if (gateway) found.Insert(0, ip);
                        else found.Add(ip);
                    }
                }
            }
            catch (Exception) { }
            return found;
        }

        public static bool IsLocal(IPAddress ip)
        {
            if (ip == null) return false;
            if (IPAddress.IsLoopback(ip)) return true;
            byte[] b = ip.GetAddressBytes();
            if (b.Length != 4) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal;
            if (b[0] == 10) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 169 && b[1] == 254) return true;
            return false;
        }

        public void Start(Mode mode, string address, IList<string> files, string folder)
        {
            Stop();
            Mode = mode;
            Folder = folder;
            Address = address;
            Token = NewToken();
            Offers.Clear();
            Received.Clear();
            Moved = 0;
            Total = 0;
            Current = "";
            if (mode == Mode.Send)
            {
                int n = 1;
                foreach (string path in files)
                {
                    FileInfo info = new FileInfo(path);
                    if (!info.Exists) continue;
                    Offers.Add(new Offer { Id = n.ToString(), Name = info.Name, Path = info.FullName, Size = info.Length, Type = Mime(info.Name) });
                    Total += info.Length;
                    n++;
                }
            }

            IPAddress bind = ParseLocal(Address);
            Exception last = null;
            for (int port = FirstPort; port < FirstPort + 20; port++)
            {
                try
                {
                    listeners.Clear();
                    ListenOn(bind, port);
                    if (!IPAddress.IsLoopback(bind)) ListenOn(IPAddress.Loopback, port);
                    foreach (string extra in Addresses())
                    {
                        IPAddress other;
                        if (!IPAddress.TryParse(extra, out other) || other.Equals(bind) || IPAddress.IsLoopback(other)) continue;
                        try { ListenOn(other, port); } catch (Exception) { }
                    }
                    Port = port;
                    last = null;
                    break;
                }
                catch (Exception e)
                {
                    last = e;
                    StopListeners();
                }
            }
            if (listeners.Count == 0) throw last ?? new IOException("No free port");
            Url = "http://" + Address + ":" + Port + "/" + Token;
            Live = true;
            foreach (TcpListener one in listeners)
            {
                TcpListener captured = one;
                Thread thread = new Thread(new ThreadStart(delegate { AcceptLoop(captured); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        static IPAddress ParseLocal(string address)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(address, out ip) || !IsLocal(ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                throw new InvalidOperationException("Only a local-network address can be used.");
            return ip;
        }

        void ListenOn(IPAddress ip, int port)
        {
            TcpListener one = new TcpListener(ip, port);
            one.Start();
            listeners.Add(one);
        }

        public void Stop()
        {
            Live = false;
            StopListeners();
        }

        void StopListeners()
        {
            foreach (TcpListener one in listeners)
            {
                try { one.Stop(); } catch (Exception) { }
            }
            listeners.Clear();
        }

        public void Dispose() { Stop(); }

        void AcceptLoop(TcpListener listen)
        {
            while (Live && listen != null)
            {
                TcpClient client = null;
                try { client = listen.AcceptTcpClient(); }
                catch (Exception) { break; }
                TcpClient captured = client;
                ThreadPool.QueueUserWorkItem(delegate { Serve(captured); });
            }
        }

        void Serve(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 120000;
                IPEndPoint remote = client.Client.RemoteEndPoint as IPEndPoint;
                if (remote == null || !IsLocal(remote.Address)) { client.Close(); return; }
                using (NetworkStream stream = client.GetStream())
                {
                    Request req = Request.Read(stream);
                    if (req == null) return;
                    if (req.ExpectContinue)
                    {
                        byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        stream.Write(cont, 0, cont.Length);
                    }
                    Handle(stream, req);
                }
            }
            catch (Exception) { }
            finally { try { client.Close(); } catch (Exception) { } }
        }

        void Handle(NetworkStream stream, Request req)
        {
            string path = req.Path;
            if (path == "/" + Token || path == "/" + Token + "/")
            {
                Html(stream, Page());
                return;
            }
            if (Mode == Mode.Send && path.StartsWith("/" + Token + "/f/"))
            {
                string id = path.Substring(("/" + Token + "/f/").Length);
                Offer offer = Find(id);
                if (offer == null) { Text(stream, 404, "Not found"); return; }
                SendFile(stream, req, offer);
                return;
            }
            if (Mode == Mode.Receive && req.Method == "POST" && path == "/" + Token + "/up")
            {
                ReceiveUpload(stream, req);
                return;
            }
            Text(stream, 404, "Not found");
        }

        Offer Find(string id)
        {
            lock (gate) foreach (Offer o in Offers) if (o.Id == id) return o;
            return null;
        }

        void SendFile(NetworkStream stream, Request req, Offer offer)
        {
            long start = 0, end = offer.Size - 1;
            bool partial = false;
            if (!string.IsNullOrEmpty(req.Range) && req.Range.StartsWith("bytes=") && offer.Size > 0)
            {
                string spec = req.Range.Substring(6);
                int dash = spec.IndexOf('-');
                if (dash >= 0)
                {
                    long a, b;
                    if (dash == 0)
                    {
                        if (long.TryParse(spec.Substring(1), out b)) { start = Math.Max(0, offer.Size - b); partial = true; }
                    }
                    else
                    {
                        if (long.TryParse(spec.Substring(0, dash), out a)) start = a;
                        if (dash + 1 < spec.Length && long.TryParse(spec.Substring(dash + 1), out b)) end = b;
                        else end = offer.Size - 1;
                        partial = true;
                    }
                    if (start < 0) start = 0;
                    if (end >= offer.Size) end = offer.Size - 1;
                    if (start > end) { Text(stream, 416, "Bad range"); return; }
                }
            }

            Current = offer.Name;
            using (FileStream file = new FileStream(offer.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                long length = offer.Size == 0 ? 0 : end - start + 1;
                StringBuilder h = new StringBuilder();
                h.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
                h.Append("Content-Type: " + offer.Type + "\r\n");
                h.Append("Content-Length: " + length + "\r\n");
                h.Append("Accept-Ranges: bytes\r\n");
                if (partial) h.Append("Content-Range: bytes " + start + "-" + end + "/" + offer.Size + "\r\n");
                h.Append("Content-Disposition: attachment; filename=\"" + AsciiName(offer.Name) + "\"; filename*=UTF-8''" + Uri.EscapeDataString(offer.Name) + "\r\n");
                h.Append("Cache-Control: no-store\r\nConnection: close\r\n\r\n");
                byte[] head = Encoding.UTF8.GetBytes(h.ToString());
                stream.Write(head, 0, head.Length);
                if (req.Method == "HEAD" || length == 0) return;
                file.Position = start;
                byte[] buf = new byte[64 * 1024];
                long left = length;
                while (left > 0)
                {
                    int n = file.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (n <= 0) break;
                    stream.Write(buf, 0, n);
                    left -= n;
                    lock (gate) Moved += n;
                }
            }
        }

        void ReceiveUpload(NetworkStream stream, Request req)
        {
            if (req.Body == null) { Text(stream, 400, "Empty"); return; }
            string bound = Boundary(req.Type);
            if (bound == null) { Text(stream, 400, "Need a file"); return; }
            Directory.CreateDirectory(Folder);
            List<string> names = Multipart.Save(req.Body, req.Length, bound, Folder, this);
            string html = PageDone(names);
            Html(stream, html);
        }

        internal string UniquePath(string name)
        {
            name = CleanName(name);
            string path = Path.Combine(Folder, name);
            if (!File.Exists(path)) return path;
            string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
            for (int i = 2; i < 1000; i++)
            {
                path = Path.Combine(Folder, stem + " (" + i + ")" + ext);
                if (!File.Exists(path)) return path;
            }
            return Path.Combine(Folder, stem + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }

        internal void NoteReceived(string path)
        {
            FileInfo info = new FileInfo(path);
            lock (gate)
            {
                Received.Insert(0, new DoneFile { Name = info.Name, Path = info.FullName, Size = info.Length });
                Current = info.Name;
            }
        }

        string Page()
        {
            return Mode == Mode.Send ? PageSend() : PageReceive();
        }

        string PageSend()
        {
            StringBuilder b = new StringBuilder();
            b.Append(Head(L.T("Files from the PC|Αρχεία από το PC")));
            b.Append("<p class='lead'>" + Enc(L.T("These files stay on your local network.|Αυτά τα αρχεία μένουν στο τοπικό σου δίκτυο.")) + "</p>");
            lock (gate)
            {
                if (Offers.Count == 0) b.Append("<p>" + Enc(L.T("No files.|Κανένα αρχείο.")) + "</p>");
                foreach (Offer o in Offers)
                {
                    b.Append("<a class='file' href='/" + Token + "/f/" + o.Id + "'>");
                    b.Append("<b class='act'>" + Enc(Action(o.Name)) + "</b>");
                    b.Append("<strong>" + Enc(o.Name) + "</strong><span>" + Enc(SizeText(o.Size)) + "</span></a>");
                }
            }
            b.Append(Foot());
            return b.ToString();
        }

        string PageReceive()
        {
            StringBuilder b = new StringBuilder();
            b.Append(Head(L.T("Send files to the PC|Στείλε αρχεία στο PC")));
            b.Append("<p class='lead'>" + Enc(L.T("Photos, videos, anything. Only this PC receives them.|Φωτογραφίες, βίντεο, οτιδήποτε. Τα παίρνει μόνο αυτό το PC.")) + "</p>");
            b.Append("<form method='post' action='/" + Token + "/up' enctype='multipart/form-data'>");
            b.Append("<label class='pick'><input type='file' name='file' multiple> " + Enc(L.T("Choose files|Διάλεξε αρχεία")) + "</label>");
            b.Append("<button type='submit'>" + Enc(L.T("Send to the PC|Στείλε στο PC")) + "</button></form>");
            b.Append(Foot());
            return b.ToString();
        }

        string PageDone(List<string> names)
        {
            StringBuilder b = new StringBuilder();
            b.Append(Head(L.T("Arrived|Έφτασαν")));
            if (names.Count == 0) b.Append("<p class='lead'>" + Enc(L.T("Nothing was sent.|Δεν στάλθηκε τίποτα.")) + "</p>");
            else
            {
                b.Append("<p class='lead'>" + Enc(L.F("{0} files are on the PC.|{0} αρχεία είναι στο PC.", names.Count)) + "</p><ul>");
                foreach (string n in names) b.Append("<li>" + Enc(n) + "</li>");
                b.Append("</ul>");
            }
            b.Append("<p><a class='file' href='/" + Token + "'>" + Enc(L.T("Send more|Στείλε κι άλλα")) + "</a></p>");
            b.Append(Foot());
            return b.ToString();
        }

        static string Head(string title)
        {
            return "<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>" +
                "<title>Missile-Ing</title><style>" +
                "html,body{margin:0;background:#0D1115;color:#F2F5F7;font:16px/1.4 'Segoe UI',sans-serif}" +
                "main{max-width:440px;margin:0 auto;padding:28px 18px 40px}" +
                "h1{font:700 28px/1 Bahnschrift,'Segoe UI',sans-serif;letter-spacing:.04em;margin:0 0 6px}" +
                ".sub{color:#9AA8B5;margin:0 0 22px}" +
                ".lead{color:#9AA8B5}" +
                ".file,button,.pick{display:block;background:#151B21;color:#F2F5F7;text-decoration:none;padding:16px 16px;margin:0 0 10px;" +
                "clip-path:polygon(0 0,calc(100% - 14px) 0,100% 14px,100% 100%,14px 100%,0 calc(100% - 14px))}" +
                ".act{display:block;color:#2EE6C8;font:700 22px/1 Bahnschrift,'Segoe UI',sans-serif;letter-spacing:.03em;text-transform:uppercase;margin:0 0 8px}" +
                ".file span{display:block;color:#9AA8B5;margin-top:4px}" +
                "button,.pick{width:100%;border:0;font:600 16px 'Segoe UI',sans-serif;background:#2EE6C8;color:#041614;text-align:center}" +
                ".pick{background:#222B34;color:#F2F5F7;margin-bottom:12px}" +
                "input{display:none}ul{padding-left:18px;color:#9AA8B5}" +
                "</style></head><body><main><h1>MISSILE-ING</h1><p class='sub'>" + Enc(title) + "</p>";
        }

        static string Foot()
        {
            return "<p class='sub'>" + Enc(L.T("Local network only. Close Missile-Ing on the PC to stop.|Μόνο τοπικό δίκτυο. Κλείσε το Missile-Ing στο PC για να σταματήσει.")) + "</p></main></body></html>";
        }

        static void Html(NetworkStream stream, string html)
        {
            byte[] body = Encoding.UTF8.GetBytes(html);
            string head = "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            byte[] h = Encoding.UTF8.GetBytes(head);
            stream.Write(h, 0, h.Length);
            stream.Write(body, 0, body.Length);
        }

        static void Text(NetworkStream stream, int code, string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            string reason = code == 404 ? "Not Found" : code == 400 ? "Bad Request" : "Error";
            string head = "HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
            byte[] h = Encoding.ASCII.GetBytes(head);
            stream.Write(h, 0, h.Length);
            stream.Write(body, 0, body.Length);
        }

        static string NewToken()
        {
            byte[] b = new byte[8];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            StringBuilder s = new StringBuilder(16);
            foreach (byte x in b) s.Append(x.ToString("x2"));
            return s.ToString();
        }

        public static string Action(string name)
        {
            string e = Path.GetExtension(name ?? "").ToLowerInvariant();
            if (e == ".mp4" || e == ".m4v" || e == ".mov" || e == ".webm" || e == ".mkv" || e == ".avi") return L.T("Download video|Κατέβασε βίντεο");
            if (e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".gif" || e == ".webp" || e == ".heic") return L.T("Download photo|Κατέβασε φωτογραφία");
            if (e == ".mp3" || e == ".wav" || e == ".m4a" || e == ".aac") return L.T("Download audio|Κατέβασε ήχο");
            return L.T("Download file|Κατέβασε αρχείο");
        }

        public static string SizeText(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.#") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (n / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }

        static string Enc(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        static string AsciiName(string name)
        {
            StringBuilder s = new StringBuilder();
            foreach (char c in name) s.Append(c < 32 || c > 126 || c == '"' || c == '\\' ? '_' : c);
            return s.Length == 0 ? "file" : s.ToString();
        }

        internal static string CleanName(string name)
        {
            name = Path.GetFileName(name ?? "");
            if (string.IsNullOrEmpty(name)) name = "file";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name == "." || name == "..") name = "file";
            return name;
        }

        static string Mime(string name)
        {
            string e = Path.GetExtension(name).ToLowerInvariant();
            if (e == ".mp4" || e == ".m4v") return "video/mp4";
            if (e == ".mov") return "video/quicktime";
            if (e == ".webm") return "video/webm";
            if (e == ".jpg" || e == ".jpeg") return "image/jpeg";
            if (e == ".png") return "image/png";
            if (e == ".gif") return "image/gif";
            if (e == ".webp") return "image/webp";
            if (e == ".heic") return "image/heic";
            if (e == ".mp3") return "audio/mpeg";
            if (e == ".wav") return "audio/wav";
            if (e == ".pdf") return "application/pdf";
            if (e == ".txt") return "text/plain";
            if (e == ".zip") return "application/zip";
            return "application/octet-stream";
        }

        static string Boundary(string type)
        {
            if (string.IsNullOrEmpty(type)) return null;
            int i = type.IndexOf("boundary=", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            string b = type.Substring(i + 9).Trim();
            if (b.StartsWith("\"")) { int q = b.IndexOf('"', 1); b = q > 0 ? b.Substring(1, q - 1) : b.Trim('"'); }
            int semi = b.IndexOf(';');
            if (semi >= 0) b = b.Substring(0, semi);
            return b.Trim();
        }

        sealed class Request
        {
            public string Method, Path, Type, Range;
            public long Length;
            public bool ExpectContinue;
            public Stream Body;

            public static Request Read(NetworkStream stream)
            {
                MemoryStream head = new MemoryStream();
                int last = 0, b;
                while ((b = stream.ReadByte()) >= 0)
                {
                    head.WriteByte((byte)b);
                    last = (last << 8) | b;
                    if (head.Length >= 4 && (last & 0xFFFFFFFF) == 0x0D0A0D0A) break;
                    if (head.Length > 16384) return null;
                }
                string text = Encoding.ASCII.GetString(head.ToArray());
                string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) return null;
                string[] first = lines[0].Split(' ');
                if (first.Length < 2) return null;
                Request r = new Request { Method = first[0].ToUpperInvariant(), Path = first[1] };
                int q = r.Path.IndexOf('?');
                if (q >= 0) r.Path = r.Path.Substring(0, q);
                for (int i = 1; i < lines.Length; i++)
                {
                    int c = lines[i].IndexOf(':');
                    if (c < 0) continue;
                    string key = lines[i].Substring(0, c).Trim(), val = lines[i].Substring(c + 1).Trim();
                    if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) r.Type = val;
                    else if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) long.TryParse(val, out r.Length);
                    else if (key.Equals("Range", StringComparison.OrdinalIgnoreCase)) r.Range = val;
                    else if (key.Equals("Expect", StringComparison.OrdinalIgnoreCase) && val.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) r.ExpectContinue = true;
                }
                if (r.Length > 0) r.Body = new LimitedStream(stream, r.Length);
                return r;
            }
        }

        sealed class LimitedStream : Stream
        {
            readonly Stream inner;
            long left;
            public LimitedStream(Stream inner, long left) { this.inner = inner; this.left = left; }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return left; } }
            public override long Position { get { return 0; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (left <= 0) return 0;
                int n = inner.Read(buffer, offset, (int)Math.Min(count, left));
                if (n > 0) left -= n;
                return n;
            }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }

        static class Multipart
        {
            public static List<string> Save(Stream body, long length, string boundary, string folder, Net net)
            {
                List<string> names = new List<string>();
                byte[] mark = Encoding.ASCII.GetBytes("--" + boundary);
                Reader r = new Reader(body, length);
                if (!r.SkipUntil(mark)) return names;
                while (true)
                {
                    int after = r.ReadByte();
                    if (after < 0) break;
                    if (after == '-') break;
                    if (after == '\r') r.ReadByte();
                    string headers = r.ReadHeaders();
                    string filename = FileName(headers);
                    if (filename != null)
                    {
                        string path = net.UniquePath(filename);
                        using (FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            r.CopyUntil(mark, file, net);
                        net.NoteReceived(path);
                        names.Add(Path.GetFileName(path));
                    }
                    else r.SkipUntil(mark);
                    int peek = r.PeekByte();
                    if (peek < 0) break;
                }
                return names;
            }

            static string FileName(string headers)
            {
                foreach (string line in headers.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int i = line.IndexOf("filename=", StringComparison.OrdinalIgnoreCase);
                    if (i < 0) continue;
                    string v = line.Substring(i + 9).Trim();
                    if (v.StartsWith("\""))
                    {
                        int q = v.IndexOf('"', 1);
                        v = q > 0 ? v.Substring(1, q - 1) : v.Trim('"');
                    }
                    else
                    {
                        int s = v.IndexOf(';');
                        if (s >= 0) v = v.Substring(0, s);
                    }
                    v = v.Trim();
                    return v.Length == 0 ? null : v;
                }
                return null;
            }

            sealed class Reader
            {
                readonly Stream s;
                long left;
                readonly byte[] buf = new byte[64 * 1024];
                int n, i;
                int push = -1;

                public Reader(Stream s, long left) { this.s = s; this.left = left; }

                public int ReadByte()
                {
                    if (push >= 0) { int p = push; push = -1; return p; }
                    if (i >= n && !Fill()) return -1;
                    return buf[i++];
                }

                public int PeekByte()
                {
                    int b = ReadByte();
                    if (b >= 0) push = b;
                    return b;
                }

                bool Fill()
                {
                    if (left <= 0) return false;
                    n = s.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    i = 0;
                    if (n <= 0) { left = 0; return false; }
                    left -= n;
                    return true;
                }

                public string ReadHeaders()
                {
                    MemoryStream m = new MemoryStream();
                    int last = 0, b;
                    while ((b = ReadByte()) >= 0)
                    {
                        m.WriteByte((byte)b);
                        last = (last << 8) | b;
                        if (m.Length >= 4 && last == 0x0D0A0D0A) break;
                        if (m.Length > 8192) break;
                    }
                    return Encoding.UTF8.GetString(m.ToArray());
                }

                public bool SkipUntil(byte[] mark)
                {
                    int matched = 0;
                    int b;
                    while ((b = ReadByte()) >= 0)
                    {
                        if (b == mark[matched])
                        {
                            matched++;
                            if (matched == mark.Length) return true;
                        }
                        else matched = b == mark[0] ? 1 : 0;
                    }
                    return false;
                }

                public void CopyUntil(byte[] mark, Stream dest, Net net)
                {
                    byte[] hold = new byte[mark.Length + 2];
                    int held = 0;
                    int b;
                    while ((b = ReadByte()) >= 0)
                    {
                        if (held < hold.Length) hold[held++] = (byte)b;
                        else
                        {
                            dest.WriteByte(hold[0]);
                            net.AddMoved(1);
                            Array.Copy(hold, 1, hold, 0, hold.Length - 1);
                            hold[hold.Length - 1] = (byte)b;
                        }
                        if (held >= mark.Length + 2 && EndsWithMark(hold, held, mark))
                        {
                            int keep = held - (mark.Length + 2);
                            if (keep > 0) { dest.Write(hold, 0, keep); net.AddMoved(keep); }
                            return;
                        }
                    }
                    if (held > 0) { dest.Write(hold, 0, held); net.AddMoved(held); }
                }

                static bool EndsWithMark(byte[] hold, int held, byte[] mark)
                {
                    if (held < mark.Length + 2) return false;
                    if (hold[held - mark.Length - 2] != '\r' || hold[held - mark.Length - 1] != '\n') return false;
                    for (int i = 0; i < mark.Length; i++) if (hold[held - mark.Length + i] != mark[i]) return false;
                    return true;
                }
            }
        }

        internal void AddMoved(long n) { lock (gate) { Moved += n; Total = Math.Max(Total, Moved); } }
    }
}
