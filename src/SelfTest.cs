// Checks the QR, the local server, a download and an upload, without a phone.
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MissileIng
{
    static class SelfTest
    {
        public static bool Run()
        {
            string log = Path.Combine(Path.GetTempPath(), "missile-ing-selftest.txt");
            StringBuilder report = new StringBuilder();
            bool ok = true;
            try
            {
                Qr qr = Qr.Encode("http://192.168.1.10:17890/aabbccddeeff0011");
                report.AppendLine("qr size " + qr.Size);
                if (qr.Size < 21 || !qr.Dark(0, 0) || qr.Dark(1, 1) == false && false) { }
                if (!qr.Dark(0, 0) || !qr.Dark(6, 0) || !qr.Dark(3, 3)) { ok = false; report.AppendLine("finder missing"); }
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "missile-ing-modules.txt"), Dump(qr));

                string work = Path.Combine(Path.GetTempPath(), "missile-ing-selftest");
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                string src = Path.Combine(work, "clip.mp4");
                File.WriteAllBytes(src, Encoding.ASCII.GetBytes("fake-video-bytes-0123456789"));

                Net net = new Net();
                net.Start(Mode.Send, "127.0.0.1", new[] { src }, work);
                report.AppendLine("send " + net.Url);
                string page = HttpGet(net.Url);
                if (page.IndexOf("clip.mp4") < 0) { ok = false; report.AppendLine("send page missing file"); }
                if (page.IndexOf("Download video") < 0 && page.IndexOf("Κατέβασε βίντεο") < 0) { ok = false; report.AppendLine("send page missing download"); }
                string body = HttpGet(net.Url + "/f/1");
                if (body != "fake-video-bytes-0123456789") { ok = false; report.AppendLine("download mismatch: " + body); }
                string missing = HttpGet("http://127.0.0.1:" + net.Port + "/nope");
                if (missing.IndexOf("Not found") < 0) { ok = false; report.AppendLine("token not required"); }
                net.Stop();
                foreach (string ip in Net.Addresses())
                {
                    net.Start(Mode.Send, ip, new[] { src }, work);
                    try
                    {
                        string lan = HttpGet("http://" + ip + ":" + net.Port + "/" + net.Token + "/f/1");
                        report.AppendLine(lan == "fake-video-bytes-0123456789" ? "lan " + ip + " ok" : "lan " + ip + " mismatch");
                        if (lan != "fake-video-bytes-0123456789") ok = false;
                    }
                    catch (Exception e) { ok = false; report.AppendLine("lan " + ip + " " + e.Message); }
                    net.Stop();
                    break;
                }
                try
                {
                    net.Start(Mode.Send, "8.8.8.8", new[] { src }, work);
                    ok = false;
                    report.AppendLine("public address was accepted");
                    net.Stop();
                }
                catch (Exception) { report.AppendLine("public address refused"); }

                net.Start(Mode.Receive, "127.0.0.1", new string[0], work);
                report.AppendLine("receive " + net.Url);
                string form = HttpGet(net.Url);
                if (form.IndexOf("multipart") < 0) { ok = false; report.AppendLine("receive page missing form"); }
                string uploaded = Upload(net.Url + "/up", "from-phone.txt", "hello-from-phone");
                report.AppendLine(uploaded.IndexOf("from-phone.txt") >= 0 ? "upload page ok" : "upload page bad");
                string saved = Path.Combine(work, "from-phone.txt");
                if (!File.Exists(saved) || File.ReadAllText(saved) != "hello-from-phone") { ok = false; report.AppendLine("upload file missing"); }
                net.Stop();
            }
            catch (Exception e)
            {
                ok = false;
                report.AppendLine(e.ToString());
            }
            report.AppendLine(ok ? "PASS" : "FAIL");
            File.WriteAllText(log, report.ToString());
            return ok;
        }

        static string Dump(Qr qr)
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine(qr.Size.ToString());
            for (int y = 0; y < qr.Size; y++)
            {
                for (int x = 0; x < qr.Size; x++) s.Append(qr.Dark(x, y) ? '1' : '0');
                s.AppendLine();
            }
            return s.ToString();
        }

        static string HttpGet(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 8000;
            try
            {
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch (WebException e)
            {
                if (e.Response == null) throw;
                using (StreamReader r = new StreamReader(e.Response.GetResponseStream(), Encoding.UTF8))
                    return r.ReadToEnd();
            }
        }

        static string Upload(string url, string name, string content)
        {
            string boundary = "----MissileIngTest";
            string body = "--" + boundary + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"" + name + "\"\r\nContent-Type: text/plain\r\n\r\n" + content + "\r\n--" + boundary + "--\r\n";
            byte[] data = Encoding.UTF8.GetBytes(body);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "multipart/form-data; boundary=" + boundary;
            req.ContentLength = data.Length;
            req.Timeout = 8000;
            using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
            using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                return r.ReadToEnd();
        }
    }
}
